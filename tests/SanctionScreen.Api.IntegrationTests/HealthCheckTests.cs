using System.Net;

namespace SanctionScreen.Api.IntegrationTests;

/// <summary>End-to-end proof of <c>GET /health</c> against a real, reachable database.</summary>
[Collection("Api collection")]
public sealed class HealthCheckTests
{
    private readonly ApiTestFixture _fixture;

    public HealthCheckTests(ApiTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Health_ReportsHealthyAgainstTheIsolatedTestDatabase()
    {
        // /health is not under /api/v1, so it needs no API key — using a
        // plain client (rather than the fixture's X-Api-Key-carrying one)
        // proves that directly rather than incidentally.
        using HttpClient client = _fixture.CreateClientWithNoDefaultHeaders();

        HttpResponseMessage response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        Assert.Equal("Healthy", body);
    }
}
