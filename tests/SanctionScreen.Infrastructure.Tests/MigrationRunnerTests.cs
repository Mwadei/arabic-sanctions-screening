using Microsoft.Data.SqlClient;
using SanctionScreen.Infrastructure.Migrations;
using Testcontainers.MsSql;

namespace SanctionScreen.Infrastructure.Tests;

/// <summary>
/// Proves <see cref="MigrationRunner"/> creates its own target database when
/// the configured connection string names one that doesn't exist yet — the
/// situation any brand-new SQL Server instance is always in (a freshly
/// started <c>docker compose</c> container included), and a gap the rest of
/// this project's tests never exercise because <see cref="ImportTestFixture"/>
/// uses Testcontainers' own default connection string, which names no
/// database at all (so it connects to <c>master</c> implicitly and never hits
/// this path). Found by actually running <c>docker compose up --build</c>
/// against a brand-new SQL Server container during Phase 7's fresh-clone
/// verification — see docs/DECISIONS.md.
/// </summary>
public sealed class MigrationRunnerTests : IAsyncLifetime
{
    private MsSqlContainer _container = null!;

    public async Task InitializeAsync()
    {
        _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
        await _container.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await _container.DisposeAsync();
    }

    [Fact]
    public async Task ApplyAsync_CreatesTheConfiguredDatabaseAndIsIdempotent()
    {
        var builder = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = "SanctionScreen_FreshDatabaseTest",
        };

        string migrationsDirectory = Path.Combine(AppContext.BaseDirectory, "Migrations");
        var runner = new MigrationRunner(builder.ConnectionString, migrationsDirectory);

        IReadOnlyList<string> firstRun = await runner.ApplyAsync();
        Assert.Equal(5, firstRun.Count);

        // Prove the schema actually landed in the named database (not master,
        // which is the only database Testcontainers' own default connection
        // string would ever touch).
        await using (var connection = new SqlConnection(builder.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = new SqlCommand(
                "SELECT COUNT(*) FROM sys.tables WHERE name = N'SchemaMigrations' AND schema_id = SCHEMA_ID(N'dbo')",
                connection);
            var tableCount = (int)(await command.ExecuteScalarAsync())!;
            Assert.Equal(1, tableCount);
        }

        // A second run against the same, now-existing database must not try
        // to recreate it or re-apply any migration.
        IReadOnlyList<string> secondRun = await runner.ApplyAsync();
        Assert.Empty(secondRun);
    }
}
