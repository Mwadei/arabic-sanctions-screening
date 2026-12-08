using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using SanctionScreen.Domain.Entities;
using SanctionScreen.Matching;

namespace SanctionScreen.Infrastructure.Import;

/// <summary>
/// Orchestrates one end-to-end list import: read a source
/// (<see cref="IListSource"/>), bulk-load it into the Staging* tables, then
/// atomically replace that source list's live rows in a single
/// <see cref="SqlTransaction"/> — see 002_create_staging_tables.sql and
/// 003_create_types_and_procedures.sql (<c>usp_MergeStagedImport</c>) for the
/// database side of this.
///
/// NameToken generation happens here, in C#, because it needs
/// <see cref="NormalizedNameBuilder"/> and <see cref="PhoneticKeyGenerator"/>
/// from SanctionScreen.Matching — but the resulting rows are bulk-inserted
/// using the exact same transaction the SQL merge ran under, so the API
/// still never observes a state where entities exist but have no tokens (or
/// vice versa): everything after staging commits or rolls back as one unit.
/// </summary>
public sealed class ListImporter
{
    private readonly string _connectionString;

    public ListImporter(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<ImportResult> ImportAsync(IListSource source, CancellationToken cancellationToken = default)
    {
        string sourceList = source.SourceListName;
        IReadOnlyList<ParsedEntity> entities = await source.ReadAsync(cancellationToken);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        long importRunId = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            INSERT INTO dbo.ListImportRun (SourceList, Status, StartedAtUtc)
            OUTPUT CAST(inserted.Id AS BIGINT)
            VALUES (@SourceList, N'Started', SYSUTCDATETIME());
            """,
            new { SourceList = sourceList },
            cancellationToken: cancellationToken));

        try
        {
            await LoadStagingTablesAsync(connection, sourceList, entities, cancellationToken);

            var (aliasCount, tokenCount) = await MergeStagedDataAsync(connection, sourceList, entities.Count, cancellationToken);

            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE dbo.ListImportRun
                SET Status = N'Succeeded', RecordCount = @RecordCount, FinishedAtUtc = SYSUTCDATETIME()
                WHERE Id = @ImportRunId;
                """,
                new { RecordCount = entities.Count, ImportRunId = importRunId },
                cancellationToken: cancellationToken));

            return new ImportResult(importRunId, sourceList, entities.Count, aliasCount, tokenCount);
        }
        catch (Exception ex)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE dbo.ListImportRun
                SET Status = N'Failed', ErrorMessage = @ErrorMessage, FinishedAtUtc = SYSUTCDATETIME()
                WHERE Id = @ImportRunId;
                """,
                new { ErrorMessage = ex.Message, ImportRunId = importRunId },
                cancellationToken: cancellationToken));
            throw;
        }
    }

    private static async Task LoadStagingTablesAsync(
        SqlConnection connection, string sourceList, IReadOnlyList<ParsedEntity> entities, CancellationToken cancellationToken)
    {
        // Staging is a working area, not transactional history: clear out
        // whatever a previous run (for any source list) left behind before
        // loading this run's rows. See docs/DECISIONS.md for why this isn't
        // scoped to concurrent imports.
        await connection.ExecuteAsync(new CommandDefinition(
            "TRUNCATE TABLE dbo.StagingSanctionedEntity; TRUNCATE TABLE dbo.StagingEntityAlias; TRUNCATE TABLE dbo.StagingEntityAttribute;",
            cancellationToken: cancellationToken));

        await BulkInsertAsync(connection, "dbo.StagingSanctionedEntity", BuildEntityTable(sourceList, entities), cancellationToken);
        await BulkInsertAsync(connection, "dbo.StagingEntityAlias", BuildAliasTable(sourceList, entities), cancellationToken);
        await BulkInsertAsync(connection, "dbo.StagingEntityAttribute", BuildAttributeTable(sourceList, entities), cancellationToken);
    }

    private async Task<(int AliasCount, int TokenCount)> MergeStagedDataAsync(
        SqlConnection connection, string sourceList, int entityCount, CancellationToken cancellationToken)
    {
        await using SqlTransaction transaction = connection.BeginTransaction();
        try
        {
            var namesToTokenize = (await connection.QueryAsync<NameToTokenize>(new CommandDefinition(
                "dbo.usp_MergeStagedImport",
                new { SourceList = sourceList },
                transaction,
                commandType: CommandType.StoredProcedure,
                cancellationToken: cancellationToken))).ToList();

            var tokenRows = BuildNameTokenRows(namesToTokenize);
            await BulkInsertAsync(connection, "dbo.NameToken", tokenRows, cancellationToken, transaction);

            int aliasCount = namesToTokenize.Count(n => n.SourceAliasId is not null);

            await transaction.CommitAsync(cancellationToken);
            return (aliasCount, tokenRows.Rows.Count);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static DataTable BuildNameTokenRows(IReadOnlyList<NameToTokenize> namesToTokenize)
    {
        var table = new DataTable();
        table.Columns.Add("EntityId", typeof(long));
        table.Columns.Add("SourceAliasId", typeof(long));
        table.Columns.Add("TokenText", typeof(string));
        table.Columns.Add("PhoneticKey", typeof(string));
        table.Columns.Add("TokenOrder", typeof(int));
        table.Columns.Add("IsConnector", typeof(bool));

        foreach (var name in namesToTokenize)
        {
            NormalizedName normalized = NormalizedNameBuilder.Build(name.NameText);
            for (int i = 0; i < normalized.Tokens.Count; i++)
            {
                NameToken token = normalized.Tokens[i];
                DataRow row = table.NewRow();
                row["EntityId"] = name.EntityId;
                row["SourceAliasId"] = (object?)name.SourceAliasId ?? DBNull.Value;
                row["TokenText"] = token.Primary;
                row["PhoneticKey"] = PhoneticKeyGenerator.GenerateKey(token.Primary);
                row["TokenOrder"] = i;
                row["IsConnector"] = token.IsConnector;
                table.Rows.Add(row);
            }
        }

        return table;
    }

    private static DataTable BuildEntityTable(string sourceList, IReadOnlyList<ParsedEntity> entities)
    {
        var table = new DataTable();
        table.Columns.Add("SourceList", typeof(string));
        table.Columns.Add("SourceId", typeof(string));
        table.Columns.Add("EntityType", typeof(string));
        table.Columns.Add("PrimaryName", typeof(string));
        table.Columns.Add("Programs", typeof(string));
        table.Columns.Add("Remarks", typeof(string));
        table.Columns.Add("ListedDate", typeof(DateTime));
        table.Columns.Add("UpdatedDate", typeof(DateTime));

        foreach (var entity in entities)
        {
            DataRow row = table.NewRow();
            row["SourceList"] = sourceList;
            row["SourceId"] = entity.SourceId;
            row["EntityType"] = entity.EntityType.ToString();
            row["PrimaryName"] = entity.PrimaryName;
            row["Programs"] = (object?)entity.Programs ?? DBNull.Value;
            row["Remarks"] = (object?)entity.Remarks ?? DBNull.Value;
            row["ListedDate"] = (object?)entity.ListedDate?.ToDateTime(TimeOnly.MinValue) ?? DBNull.Value;
            row["UpdatedDate"] = (object?)entity.UpdatedDate?.ToDateTime(TimeOnly.MinValue) ?? DBNull.Value;
            table.Rows.Add(row);
        }

        return table;
    }

    private static DataTable BuildAliasTable(string sourceList, IReadOnlyList<ParsedEntity> entities)
    {
        var table = new DataTable();
        table.Columns.Add("SourceList", typeof(string));
        table.Columns.Add("SourceId", typeof(string));
        table.Columns.Add("AliasName", typeof(string));
        table.Columns.Add("AliasType", typeof(string));

        foreach (var entity in entities)
        {
            foreach (var alias in entity.Aliases)
            {
                DataRow row = table.NewRow();
                row["SourceList"] = sourceList;
                row["SourceId"] = entity.SourceId;
                row["AliasName"] = alias.AliasName;
                row["AliasType"] = alias.AliasType;
                table.Rows.Add(row);
            }
        }

        return table;
    }

    private static DataTable BuildAttributeTable(string sourceList, IReadOnlyList<ParsedEntity> entities)
    {
        var table = new DataTable();
        table.Columns.Add("SourceList", typeof(string));
        table.Columns.Add("SourceId", typeof(string));
        table.Columns.Add("DateOfBirth", typeof(DateTime));
        table.Columns.Add("Nationality", typeof(string));
        table.Columns.Add("PlaceOfBirth", typeof(string));

        foreach (var entity in entities)
        {
            foreach (var attribute in entity.Attributes)
            {
                DataRow row = table.NewRow();
                row["SourceList"] = sourceList;
                row["SourceId"] = entity.SourceId;
                row["DateOfBirth"] = (object?)attribute.DateOfBirth?.ToDateTime(TimeOnly.MinValue) ?? DBNull.Value;
                row["Nationality"] = (object?)attribute.Nationality ?? DBNull.Value;
                row["PlaceOfBirth"] = (object?)attribute.PlaceOfBirth ?? DBNull.Value;
                table.Rows.Add(row);
            }
        }

        return table;
    }

    private static async Task BulkInsertAsync(
        SqlConnection connection, string destinationTable, DataTable table, CancellationToken cancellationToken, SqlTransaction? transaction = null)
    {
        using var bulkCopy = transaction is null
            ? new SqlBulkCopy(connection)
            : new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction);

        bulkCopy.DestinationTableName = destinationTable;
        foreach (DataColumn column in table.Columns)
        {
            bulkCopy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
        }

        await bulkCopy.WriteToServerAsync(table, cancellationToken);
    }

    /// <summary>Matches the result set shape of usp_MergeStagedImport.</summary>
    private sealed record NameToTokenize(long EntityId, long? SourceAliasId, string NameText);
}
