using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SanctionScreen.Infrastructure.Import;
using SanctionScreen.Infrastructure.Migrations;
using Testcontainers.MsSql;

namespace SanctionScreen.Api.IntegrationTests;

/// <summary>
/// Starts one disposable SQL Server 2022 container (same Testcontainers
/// pattern <c>SanctionScreen.Infrastructure.Tests.ImportTestFixture</c>
/// already uses — reused here rather than reinvented), applies every
/// migration, imports the synthetic sample list, then boots the real
/// <see cref="Program"/> (the actual API, full HTTP pipeline, real
/// middleware/auth/rate-limiting) against that isolated database via
/// <see cref="WebApplicationFactory{TEntryPoint}"/>. Shared (via
/// <c>IClassFixture</c>) across every test in this assembly's test classes,
/// since each collection fixture instance means a fresh container is
/// expensive to start once per test.
///
/// Deliberately never touches the long-lived <c>docker compose</c>
/// container (<c>sanctionscreen-sql</c>) that holds the real OFAC-SDN import
/// for manual testing — every assertion in this suite is scoped to data this
/// fixture itself imported, so nothing here can be sensitive to whatever is
/// sitting in that container at the time the suite runs.
/// </summary>
public sealed class ApiTestFixture : IAsyncLifetime
{
    public const string ApiKey = "integration-test-api-key-fixture";
    public const string AdminApiKey = "integration-test-admin-key-fixture";

    private MsSqlContainer _container = null!;
    private WebApplicationFactory<Program> _factory = null!;

    public string ConnectionString { get; private set; } = string.Empty;
    public HttpClient Client { get; private set; } = null!;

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
        var importer = new ListImporter(ConnectionString);
        await importer.ImportAsync(new SyntheticCsvListSource(csvPath));

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configBuilder) =>
            {
                // Overrides appsettings.json's empty placeholders (and any
                // local user-secrets on this machine) with this fixture's
                // own isolated database and test-only keys — nothing here
                // reads real secrets or touches the long-lived dev database.
                configBuilder.AddInMemoryCollection(new Dictionary<string, string?>
                {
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

    /// <summary>
    /// A fresh <see cref="HttpClient"/> wired to the same in-memory test
    /// server as <see cref="Client"/>, but with none of its default headers —
    /// for the auth tests that need to send no (or a wrong) API key of their
    /// own rather than inheriting the shared client's valid one.
    /// </summary>
    public HttpClient CreateClientWithNoDefaultHeaders() => _factory.CreateClient();
}
