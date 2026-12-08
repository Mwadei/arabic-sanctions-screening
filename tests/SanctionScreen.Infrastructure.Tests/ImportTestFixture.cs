using SanctionScreen.Infrastructure.Import;
using SanctionScreen.Infrastructure.Migrations;
using Testcontainers.MsSql;

namespace SanctionScreen.Infrastructure.Tests;

/// <summary>
/// Starts one disposable SQL Server 2022 container, applies every migration
/// in database/migrations/, and imports the synthetic sample list exactly
/// once — shared (via <c>IClassFixture</c>) across every test in
/// <see cref="ImportIntegrationTests"/>, since xUnit otherwise constructs a
/// fresh instance of the test class (and would re-run <c>IAsyncLifetime</c>)
/// per [Fact], which would mean a new container and a new import per test.
/// </summary>
public sealed class ImportTestFixture : IAsyncLifetime
{
    private MsSqlContainer _container = null!;

    public string ConnectionString { get; private set; } = string.Empty;
    public ImportResult ImportResult { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();

        string migrationsDirectory = Path.Combine(AppContext.BaseDirectory, "Migrations");
        var runner = new MigrationRunner(ConnectionString, migrationsDirectory);
        IReadOnlyList<string> applied = await runner.ApplyAsync();
        if (applied.Count != 5)
        {
            throw new InvalidOperationException($"Expected 5 migrations to apply, applied {applied.Count}: {string.Join(", ", applied)}");
        }

        string csvPath = Path.Combine(AppContext.BaseDirectory, "TestData", "synthetic-list.csv");
        var source = new SyntheticCsvListSource(csvPath);
        var importer = new ListImporter(ConnectionString);
        ImportResult = await importer.ImportAsync(source);
    }

    public async Task DisposeAsync()
    {
        await _container.DisposeAsync();
    }
}
