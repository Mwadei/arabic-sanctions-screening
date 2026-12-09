using SanctionScreen.Infrastructure.Import;
using SanctionScreen.Infrastructure.Postgres.Import;
using SanctionScreen.Infrastructure.Postgres.Migrations;
using Testcontainers.PostgreSql;

namespace SanctionScreen.Infrastructure.Postgres.Tests;

/// <summary>
/// Starts one disposable PostgreSQL container, applies every migration in
/// database/migrations-postgres/, and imports the synthetic sample list
/// exactly once — shared (via <c>IClassFixture</c>) across every test in
/// <see cref="PostgresImportIntegrationTests"/>, the exact same pattern
/// <c>SanctionScreen.Infrastructure.Tests.ImportTestFixture</c> uses for the
/// SQL Server path.
/// </summary>
public sealed class PostgresImportTestFixture : IAsyncLifetime
{
    private PostgreSqlContainer _container = null!;

    public string ConnectionString { get; private set; } = string.Empty;
    public ImportResult ImportResult { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder("postgres:16-alpine").Build();
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();

        string migrationsDirectory = Path.Combine(AppContext.BaseDirectory, "Migrations");
        var runner = new PostgresMigrationRunner(ConnectionString, migrationsDirectory);
        IReadOnlyList<string> applied = await runner.ApplyAsync();
        if (applied.Count != 3)
        {
            throw new InvalidOperationException($"Expected 3 migrations to apply, applied {applied.Count}: {string.Join(", ", applied)}");
        }

        string csvPath = Path.Combine(AppContext.BaseDirectory, "TestData", "synthetic-list.csv");
        var source = new SyntheticCsvListSource(csvPath);
        var importer = new PostgresListImporter(ConnectionString);
        ImportResult = await importer.ImportAsync(source);
    }

    public async Task DisposeAsync()
    {
        await _container.DisposeAsync();
    }
}
