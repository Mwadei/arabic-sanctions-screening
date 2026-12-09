using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using SanctionScreen.Infrastructure.Import;
using SanctionScreen.Infrastructure.Postgres.Import;
using SanctionScreen.Infrastructure.Postgres.Migrations;
using Testcontainers.PostgreSql;

namespace SanctionScreen.Api.IntegrationTests;

/// <summary>
/// The PostgreSQL-provider counterpart of <see cref="ApiTestFixture"/>: starts
/// one disposable PostgreSQL container, applies every migration in
/// database/migrations-postgres/, imports the synthetic sample list, then
/// boots the real <see cref="Program"/> with <c>Database:Provider</c>
/// overridden to <c>Postgres</c> — the single, focused end-to-end proof this
/// project needed that the dual-provider switch actually wires up a working
/// API against PostgreSQL, without duplicating the full 15-test SQL Server
/// suite <see cref="ApiTestFixture"/> already covers (see
/// docs/DECISIONS.md).
///
/// Entirely separate from <see cref="ApiTestCollection"/>/<see cref="ApiTestFixture"/>:
/// its own collection definition below means xUnit never runs a test using
/// this fixture at the same time as (or interleaved in a way that shares
/// state with) the SQL Server suite — two independent containers, two
/// independent in-memory hosts.
/// </summary>
public sealed class PostgresApiTestFixture : IAsyncLifetime
{
    public const string ApiKey = "integration-test-api-key-fixture-pg";
    public const string AdminApiKey = "integration-test-admin-key-fixture-pg";

    private PostgreSqlContainer _container = null!;
    private WebApplicationFactory<Program> _factory = null!;

    public string ConnectionString { get; private set; } = string.Empty;
    public HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _container = new PostgreSqlBuilder("postgres:16-alpine").Build();
        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();

        string migrationsDirectory = Path.Combine(AppContext.BaseDirectory, "MigrationsPostgres");
        var runner = new PostgresMigrationRunner(ConnectionString, migrationsDirectory);
        IReadOnlyList<string> applied = await runner.ApplyAsync();
        if (applied.Count != 3)
        {
            throw new InvalidOperationException($"Expected 3 Postgres migrations to apply, applied {applied.Count}: {string.Join(", ", applied)}");
        }

        string csvPath = Path.Combine(AppContext.BaseDirectory, "TestData", "synthetic-list.csv");
        var importer = new PostgresListImporter(ConnectionString);
        await importer.ImportAsync(new SyntheticCsvListSource(csvPath));

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:Provider"] = "Postgres",
                    ["ConnectionStrings:SanctionScreen"] = ConnectionString,
                    ["ApiKeys:ApiKey"] = ApiKey,
                    ["ApiKeys:AdminApiKey"] = AdminApiKey,
                });
            });
        });

        Client = _factory.CreateClient();
        Client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
        await _container.DisposeAsync();
    }

    /// <summary>Same role as <see cref="ApiTestFixture.CreateClientWithNoDefaultHeaders"/> — a client with no API key, for <c>/health</c>, which needs none.</summary>
    public HttpClient CreateClientWithNoDefaultHeaders() => _factory.CreateClient();
}

/// <summary>Same role as <see cref="ApiTestCollection"/>, for the Postgres-backed fixture — a distinct collection name so xUnit treats the two suites as fully independent.</summary>
[CollectionDefinition("Postgres Api collection")]
public sealed class PostgresApiTestCollection : ICollectionFixture<PostgresApiTestFixture>
{
}
