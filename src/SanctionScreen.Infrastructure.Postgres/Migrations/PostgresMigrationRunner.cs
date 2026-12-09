using Npgsql;

namespace SanctionScreen.Infrastructure.Postgres.Migrations;

/// <summary>
/// Applies the numbered <c>.sql</c> files in <c>database/migrations-postgres/</c>,
/// in filename order, tracking which ones have already run in a
/// <c>schema_migrations</c> table — same tracking-table idea as
/// <c>SanctionScreen.Infrastructure.Migrations.MigrationRunner</c> (see that
/// class's own doc comment for the SQL Server side of this pattern), adapted
/// for PostgreSQL.
///
/// Dramatically simpler than the SQL Server runner, and deliberately so:
/// <c>sqlcmd</c>-style <c>GO</c> batch separators are a SQL Server client
/// convention with no PostgreSQL equivalent, so there is nothing to split a
/// migration file on at all. Each file's entire text is sent to PostgreSQL as
/// one <see cref="NpgsqlCommand"/> whose <see cref="NpgsqlCommand.CommandText"/>
/// has no parameters — Npgsql sends a parameterless, multi-statement command
/// text via the "simple query" wire protocol, which hands the WHOLE script to
/// PostgreSQL's own server-side parser as one unit. That parser already fully
/// understands dollar-quoted function bodies (<c>CREATE FUNCTION ... AS $$ ...
/// $$</c>), including any semicolons inside them, so nothing in this class
/// ever needs to reason about where one statement ends and the next begins —
/// unlike the SQL Server runner's regex-based <c>GO</c> splitter, there is no
/// naive semicolon-splitting here to get wrong. This is also why each
/// migration file here can safely contain a mix of plain DDL statements and
/// one or more <c>CREATE FUNCTION</c> bodies without needing to be broken into
/// several files the way the SQL Server schema's <c>CREATE TYPE</c> (which
/// must be its own batch before a procedure can reference it) does.
/// </summary>
public sealed class PostgresMigrationRunner
{
    private readonly string _connectionString;
    private readonly string _migrationsDirectory;

    public PostgresMigrationRunner(string connectionString, string migrationsDirectory)
    {
        _connectionString = connectionString;
        _migrationsDirectory = migrationsDirectory;
    }

    /// <summary>
    /// Applies every migration file not yet recorded in
    /// <c>schema_migrations</c>, in filename order. Returns the filenames
    /// actually applied (empty if the database was already up to date).
    ///
    /// Unlike the SQL Server runner, this does not need to create the target
    /// database itself first: every PostgreSQL connection string this project
    /// is ever configured with — Testcontainers' own generated one, or a
    /// Neon connection string the developer creates by hand — already names
    /// an existing database (PostgreSQL, unlike a bare SQL Server instance,
    /// has no "no databases beyond the system ones yet" scenario this project
    /// needs to handle: Neon always provisions a default database, and
    /// Testcontainers.PostgreSql's container always starts with one already
    /// created). Creating a database in PostgreSQL also has to run outside
    /// any open transaction and against a different database first, which
    /// would add real complexity for a scenario that cannot actually occur
    /// here — see docs/DECISIONS.md.
    /// </summary>
    public async Task<IReadOnlyList<string>> ApplyAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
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

    private IEnumerable<string> GetMigrationFilesInOrder()
    {
        if (!Directory.Exists(_migrationsDirectory))
        {
            return Enumerable.Empty<string>();
        }

        return Directory.GetFiles(_migrationsDirectory, "*.sql")
            .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
    }

    private static async Task EnsureMigrationsTableAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        const string sql = """
            CREATE TABLE IF NOT EXISTS schema_migrations
            (
                migration_id    TEXT NOT NULL PRIMARY KEY,
                applied_at_utc  TIMESTAMPTZ NOT NULL DEFAULT now()
            );
            """;

        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<HashSet<string>> GetAppliedMigrationsAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        await using var command = new NpgsqlCommand("SELECT migration_id FROM schema_migrations", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }

    private static async Task ApplyMigrationAsync(NpgsqlConnection connection, string fileName, string script, CancellationToken cancellationToken)
    {
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
        try
        {
            // The whole file, as one parameterless command: see this class's
            // doc comment for why that is enough to run every statement in
            // it (DDL, and any dollar-quoted CREATE FUNCTION bodies) safely,
            // with no client-side splitting at all.
            await using (var command = new NpgsqlCommand(script, connection, transaction))
            {
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var recordCommand = new NpgsqlCommand(
                "INSERT INTO schema_migrations (migration_id) VALUES (@MigrationId)", connection, transaction))
            {
                recordCommand.Parameters.AddWithValue("MigrationId", fileName);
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
}
