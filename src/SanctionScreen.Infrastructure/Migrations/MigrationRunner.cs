using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace SanctionScreen.Infrastructure.Migrations;

/// <summary>
/// Applies the numbered <c>.sql</c> files in <c>database/migrations/</c>, in
/// filename order, tracking which ones have already run in a
/// <c>dbo.SchemaMigrations</c> table so re-running this is a safe no-op.
///
/// Hand-rolled rather than a migration-runner package (DbUp was the
/// documented candidate — see docs/DECISIONS.md for why a small hand-rolled
/// runner won out instead): the only real complexity a plain
/// <c>SqlCommand.ExecuteNonQuery</c> can't handle is that <c>sqlcmd</c>-style
/// <c>GO</c> batch separators aren't real T-SQL — they're a client-side
/// convention — so a migration file containing more than one batch (e.g. a
/// <c>CREATE TYPE</c> followed by a <c>CREATE PROCEDURE</c> that uses it,
/// which must be its own batch) has to be split on <c>GO</c> lines before
/// executing. That splitter is the entire interesting part of this class.
/// </summary>
public sealed class MigrationRunner
{
    private static readonly Regex GoSeparator = new(
        @"^\s*GO\s*$",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly string _connectionString;
    private readonly string _migrationsDirectory;

    public MigrationRunner(string connectionString, string migrationsDirectory)
    {
        _connectionString = connectionString;
        _migrationsDirectory = migrationsDirectory;
    }

    /// <summary>
    /// Applies every migration file not yet recorded in
    /// <c>dbo.SchemaMigrations</c>, in filename order. Returns the filenames
    /// actually applied (empty if the database was already up to date).
    /// Creates the target database itself first if it doesn't exist yet —
    /// a brand-new SQL Server instance (such as a freshly started
    /// <c>docker compose</c> container) has no databases beyond the system
    /// ones, and the configured connection string names one specifically
    /// (<c>SanctionScreen</c>), which nothing else ever creates.
    /// </summary>
    public async Task<IReadOnlyList<string>> ApplyAsync(CancellationToken cancellationToken = default)
    {
        await EnsureDatabaseExistsAsync(cancellationToken);

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await EnsureMigrationsTableAsync(connection, cancellationToken);
        var alreadyApplied = await GetAppliedMigrationsAsync(connection, cancellationToken);

        var applied = new List<string>();
        foreach (string filePath in GetMigrationFilesInOrder())
        {
            string fileName = Path.GetFileName(filePath);
            if (alreadyApplied.Contains(fileName))
            {
                continue;
            }

            string script = await File.ReadAllTextAsync(filePath, cancellationToken);
            await ApplyMigrationAsync(connection, fileName, script, cancellationToken);
            applied.Add(fileName);
        }

        return applied;
    }

    /// <summary>
    /// Connects to <c>master</c> on the same server (same credentials, just a
    /// different <c>Initial Catalog</c>) and creates the configured
    /// connection string's target database if it isn't there yet. A no-op
    /// when no specific database is configured, or it's already
    /// <c>master</c> itself (e.g. Testcontainers' default connection string,
    /// which names no database at all).
    /// </summary>
    private async Task EnsureDatabaseExistsAsync(CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(_connectionString);
        string databaseName = builder.InitialCatalog;
        if (string.IsNullOrEmpty(databaseName) || string.Equals(databaseName, "master", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        builder.InitialCatalog = "master";
        await using var masterConnection = new SqlConnection(builder.ConnectionString);
        await masterConnection.OpenAsync(cancellationToken);

        string escapedIdentifier = databaseName.Replace("]", "]]");
        string escapedLiteral = databaseName.Replace("'", "''");
        string sql = $"IF DB_ID(N'{escapedLiteral}') IS NULL CREATE DATABASE [{escapedIdentifier}];";

        await using var command = new SqlCommand(sql, masterConnection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private IEnumerable<string> GetMigrationFilesInOrder()
    {
        if (!Directory.Exists(_migrationsDirectory))
        {
            return Enumerable.Empty<string>();
        }

        return Directory.GetFiles(_migrationsDirectory, "*.sql")
            .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
    }

    private static async Task EnsureMigrationsTableAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        const string sql = """
            IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = N'SchemaMigrations' AND schema_id = SCHEMA_ID(N'dbo'))
            BEGIN
                CREATE TABLE dbo.SchemaMigrations
                (
                    MigrationId   NVARCHAR(260) NOT NULL,
                    AppliedAtUtc  DATETIME2(3)  NOT NULL CONSTRAINT DF_SchemaMigrations_AppliedAtUtc DEFAULT (SYSUTCDATETIME()),
                    CONSTRAINT PK_SchemaMigrations PRIMARY KEY CLUSTERED (MigrationId)
                );
            END
            """;

        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<HashSet<string>> GetAppliedMigrationsAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        await using var command = new SqlCommand("SELECT MigrationId FROM dbo.SchemaMigrations", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }

    private static async Task ApplyMigrationAsync(SqlConnection connection, string fileName, string script, CancellationToken cancellationToken)
    {
        var batches = SplitIntoBatches(script);

        await using SqlTransaction transaction = connection.BeginTransaction();
        try
        {
            foreach (string batch in batches)
            {
                await using var command = new SqlCommand(batch, connection, transaction);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var recordCommand = new SqlCommand(
                "INSERT INTO dbo.SchemaMigrations (MigrationId) VALUES (@MigrationId)", connection, transaction))
            {
                recordCommand.Parameters.AddWithValue("@MigrationId", fileName);
                await recordCommand.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static IReadOnlyList<string> SplitIntoBatches(string script)
    {
        return GoSeparator.Split(script)
            .Select(batch => batch.Trim())
            .Where(batch => batch.Length > 0)
            .ToList();
    }
}
