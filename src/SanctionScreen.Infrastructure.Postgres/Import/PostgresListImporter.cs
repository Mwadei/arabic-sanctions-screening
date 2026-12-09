using Dapper;
using Npgsql;
using NpgsqlTypes;
using SanctionScreen.Domain.Entities;
using SanctionScreen.Infrastructure.Import;
using SanctionScreen.Matching;

namespace SanctionScreen.Infrastructure.Postgres.Import;

/// <summary>
/// The PostgreSQL equivalent of
/// <c>SanctionScreen.Infrastructure.Import.ListImporter</c>: orchestrates one
/// end-to-end list import — read a source (<see cref="IListSource"/>,
/// reused directly from <c>SanctionScreen.Infrastructure</c> rather than
/// duplicated: <see cref="IListSource"/>, <see cref="ParsedEntity"/>,
/// <see cref="SyntheticCsvListSource"/> and <see cref="OfacSdnListSource"/>
/// are all plain parsing code with zero SQL-Server-specific coupling, so this
/// project references <c>SanctionScreen.Infrastructure</c> and uses them
/// as-is — see docs/DECISIONS.md), bulk-load it into the staging_* tables,
/// then atomically replace that source list's live rows via
/// <c>merge_staged_import()</c> inside a single transaction.
///
/// Where the SQL Server importer uses <c>SqlBulkCopy</c>, this uses Npgsql's
/// native binary <c>COPY</c> protocol (<see cref="NpgsqlConnection.BeginBinaryImportAsync"/>)
/// — the fastest bulk-load path PostgreSQL offers, and the direct analog of
/// <c>SqlBulkCopy</c> (see docs/DECISIONS.md "No SqlBulkCopy" entry). Name
/// tokens are still generated here in C#, using the exact same
/// <see cref="NormalizedNameBuilder"/>/<see cref="PhoneticKeyGenerator"/> from
/// <c>SanctionScreen.Matching</c> the SQL Server importer uses, and
/// COPY-imported under the SAME <see cref="NpgsqlTransaction"/> the merge ran
/// under, so the API never observes a state where entities exist but have no
/// tokens (or vice versa) here either.
/// </summary>
public sealed class PostgresListImporter
{
    private readonly string _connectionString;

    public PostgresListImporter(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<ImportResult> ImportAsync(IListSource source, CancellationToken cancellationToken = default)
    {
        string sourceList = source.SourceListName;
        IReadOnlyList<ParsedEntity> entities = await source.ReadAsync(cancellationToken);

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        long importRunId = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            INSERT INTO list_import_run (source_list, status, started_at_utc)
            VALUES (@SourceList, 'Started', now())
            RETURNING id;
            """,
            new { SourceList = sourceList },
            cancellationToken: cancellationToken));

        try
        {
            await LoadStagingTablesAsync(connection, sourceList, entities, cancellationToken);

            var (aliasCount, tokenCount) = await MergeStagedDataAsync(connection, sourceList, cancellationToken);

            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE list_import_run
                SET status = 'Succeeded', record_count = @RecordCount, finished_at_utc = now()
                WHERE id = @ImportRunId;
                """,
                new { RecordCount = entities.Count, ImportRunId = importRunId },
                cancellationToken: cancellationToken));

            return new ImportResult(importRunId, sourceList, entities.Count, aliasCount, tokenCount);
        }
        catch (Exception ex)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE list_import_run
                SET status = 'Failed', error_message = @ErrorMessage, finished_at_utc = now()
                WHERE id = @ImportRunId;
                """,
                new { ErrorMessage = ex.Message, ImportRunId = importRunId },
                cancellationToken: cancellationToken));
            throw;
        }
    }

    private static async Task LoadStagingTablesAsync(
        NpgsqlConnection connection, string sourceList, IReadOnlyList<ParsedEntity> entities, CancellationToken cancellationToken)
    {
        // Staging is a working area, not transactional history — same
        // documented scope limitation as the SQL Server importer (see its own
        // comment): cleared out before every import run, regardless of
        // source list, not scoped to concurrent imports.
        await connection.ExecuteAsync(new CommandDefinition(
            "TRUNCATE TABLE staging_sanctioned_entity; TRUNCATE TABLE staging_entity_alias; TRUNCATE TABLE staging_entity_attribute;",
            cancellationToken: cancellationToken));

        await CopyEntitiesAsync(connection, sourceList, entities, cancellationToken);
        await CopyAliasesAsync(connection, sourceList, entities, cancellationToken);
        await CopyAttributesAsync(connection, sourceList, entities, cancellationToken);
    }

    private static async Task CopyEntitiesAsync(
        NpgsqlConnection connection, string sourceList, IReadOnlyList<ParsedEntity> entities, CancellationToken cancellationToken)
    {
        await using var writer = await connection.BeginBinaryImportAsync(
            "COPY staging_sanctioned_entity (source_list, source_id, entity_type, primary_name, programs, remarks, listed_date, updated_date) FROM STDIN (FORMAT BINARY)",
            cancellationToken);

        foreach (ParsedEntity entity in entities)
        {
            await writer.StartRowAsync(cancellationToken);
            await writer.WriteAsync(sourceList, NpgsqlDbType.Text, cancellationToken);
            await writer.WriteAsync(entity.SourceId, NpgsqlDbType.Text, cancellationToken);
            await writer.WriteAsync(entity.EntityType.ToString(), NpgsqlDbType.Text, cancellationToken);
            await writer.WriteAsync(entity.PrimaryName, NpgsqlDbType.Text, cancellationToken);
            await WriteNullableStringAsync(writer, entity.Programs, cancellationToken);
            await WriteNullableStringAsync(writer, entity.Remarks, cancellationToken);
            await WriteNullableDateAsync(writer, entity.ListedDate, cancellationToken);
            await WriteNullableDateAsync(writer, entity.UpdatedDate, cancellationToken);
        }

        await writer.CompleteAsync(cancellationToken);
    }

    private static async Task CopyAliasesAsync(
        NpgsqlConnection connection, string sourceList, IReadOnlyList<ParsedEntity> entities, CancellationToken cancellationToken)
    {
        await using var writer = await connection.BeginBinaryImportAsync(
            "COPY staging_entity_alias (source_list, source_id, alias_name, alias_type) FROM STDIN (FORMAT BINARY)",
            cancellationToken);

        foreach (ParsedEntity entity in entities)
        {
            foreach (ParsedAlias alias in entity.Aliases)
            {
                await writer.StartRowAsync(cancellationToken);
                await writer.WriteAsync(sourceList, NpgsqlDbType.Text, cancellationToken);
                await writer.WriteAsync(entity.SourceId, NpgsqlDbType.Text, cancellationToken);
                await writer.WriteAsync(alias.AliasName, NpgsqlDbType.Text, cancellationToken);
                await writer.WriteAsync(alias.AliasType, NpgsqlDbType.Text, cancellationToken);
            }
        }

        await writer.CompleteAsync(cancellationToken);
    }

    private static async Task CopyAttributesAsync(
        NpgsqlConnection connection, string sourceList, IReadOnlyList<ParsedEntity> entities, CancellationToken cancellationToken)
    {
        await using var writer = await connection.BeginBinaryImportAsync(
            "COPY staging_entity_attribute (source_list, source_id, date_of_birth, nationality, place_of_birth) FROM STDIN (FORMAT BINARY)",
            cancellationToken);

        foreach (ParsedEntity entity in entities)
        {
            foreach (ParsedAttribute attribute in entity.Attributes)
            {
                await writer.StartRowAsync(cancellationToken);
                await writer.WriteAsync(sourceList, NpgsqlDbType.Text, cancellationToken);
                await writer.WriteAsync(entity.SourceId, NpgsqlDbType.Text, cancellationToken);
                await WriteNullableDateAsync(writer, attribute.DateOfBirth, cancellationToken);
                await WriteNullableStringAsync(writer, attribute.Nationality, cancellationToken);
                await WriteNullableStringAsync(writer, attribute.PlaceOfBirth, cancellationToken);
            }
        }

        await writer.CompleteAsync(cancellationToken);
    }

    private async Task<(int AliasCount, int TokenCount)> MergeStagedDataAsync(
        NpgsqlConnection connection, string sourceList, CancellationToken cancellationToken)
    {
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            var namesToTokenize = (await connection.QueryAsync<NameToTokenize>(new CommandDefinition(
                """SELECT * FROM merge_staged_import(@SourceList)""",
                new { SourceList = sourceList },
                transaction,
                cancellationToken: cancellationToken))).ToList();

            int tokenCount = await CopyNameTokensAsync(connection, namesToTokenize, cancellationToken);
            int aliasCount = namesToTokenize.Count(n => n.SourceAliasId is not null);

            await transaction.CommitAsync(cancellationToken);
            return (aliasCount, tokenCount);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static async Task<int> CopyNameTokensAsync(
        NpgsqlConnection connection, IReadOnlyList<NameToTokenize> namesToTokenize, CancellationToken cancellationToken)
    {
        await using var writer = await connection.BeginBinaryImportAsync(
            "COPY name_token (entity_id, source_alias_id, token_text, phonetic_key, token_order, is_connector) FROM STDIN (FORMAT BINARY)",
            cancellationToken);

        int tokenCount = 0;
        foreach (NameToTokenize name in namesToTokenize)
        {
            NormalizedName normalized = NormalizedNameBuilder.Build(name.NameText);
            for (int i = 0; i < normalized.Tokens.Count; i++)
            {
                NameToken token = normalized.Tokens[i];
                await writer.StartRowAsync(cancellationToken);
                await writer.WriteAsync(name.EntityId, NpgsqlDbType.Bigint, cancellationToken);
                if (name.SourceAliasId is long sourceAliasId)
                {
                    await writer.WriteAsync(sourceAliasId, NpgsqlDbType.Bigint, cancellationToken);
                }
                else
                {
                    await writer.WriteNullAsync(cancellationToken);
                }

                await writer.WriteAsync(token.Primary, NpgsqlDbType.Text, cancellationToken);
                await writer.WriteAsync(PhoneticKeyGenerator.GenerateKey(token.Primary), NpgsqlDbType.Text, cancellationToken);
                await writer.WriteAsync(i, NpgsqlDbType.Integer, cancellationToken);
                await writer.WriteAsync(token.IsConnector, NpgsqlDbType.Boolean, cancellationToken);
                tokenCount++;
            }
        }

        await writer.CompleteAsync(cancellationToken);
        return tokenCount;
    }

    private static Task WriteNullableStringAsync(NpgsqlBinaryImporter writer, string? value, CancellationToken cancellationToken) =>
        value is null ? writer.WriteNullAsync(cancellationToken) : writer.WriteAsync(value, NpgsqlDbType.Text, cancellationToken);

    private static Task WriteNullableDateAsync(NpgsqlBinaryImporter writer, DateOnly? value, CancellationToken cancellationToken) =>
        value is null ? writer.WriteNullAsync(cancellationToken) : writer.WriteAsync(value.Value, NpgsqlDbType.Date, cancellationToken);

    /// <summary>Matches the result set shape of <c>merge_staged_import</c>.</summary>
    private sealed record NameToTokenize(long EntityId, long? SourceAliasId, string NameText);
}
