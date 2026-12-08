using System.Net;
using System.Net.Http.Json;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Api.IntegrationTests;

/// <summary>
/// End-to-end proof of <c>GET /api/v1/lists/status</c> and the admin-gated
/// <c>POST /api/v1/lists/refresh</c>, both allowed (valid admin key) and
/// forbidden (missing one).
/// </summary>
[Collection("Api collection")]
public sealed class ListsEndpointTests
{
    private readonly ApiTestFixture _fixture;

    public ListsEndpointTests(ApiTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task GetStatus_ReportsTheSyntheticImportThisFixtureRanAtStartup()
    {
        HttpResponseMessage response = await _fixture.Client.GetAsync("/api/v1/lists/status");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        List<ListStatusEntry>? entries = await response.Content.ReadFromJsonAsync<List<ListStatusEntry>>(TestJson.Options);

        Assert.NotNull(entries);
        ListStatusEntry synthetic = Assert.Single(entries!, e => e.SourceList == "SYNTHETIC");
        Assert.Equal("Succeeded", synthetic.Status);
        Assert.Equal(50, synthetic.RecordCount);
    }

    [Fact]
    public async Task Refresh_WithAValidAdminKey_ReRunsTheSyntheticImportSuccessfully()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/lists/refresh")
        {
            Content = JsonContent.Create<object?>(null),
        };
        request.Headers.Add("X-Api-Key", ApiTestFixture.ApiKey);
        request.Headers.Add("X-Admin-Api-Key", ApiTestFixture.AdminApiKey);

        HttpResponseMessage response = await _fixture.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        ImportSummary? summary = await response.Content.ReadFromJsonAsync<ImportSummary>(TestJson.Options);

        Assert.NotNull(summary);
        Assert.Equal("SYNTHETIC", summary!.SourceList);
        Assert.Equal(50, summary.EntityCount);
    }

    [Fact]
    public async Task Refresh_WithoutAnAdminKey_IsForbiddenEvenWithAValidApiKey()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/lists/refresh")
        {
            Content = JsonContent.Create<object?>(null),
        };
        request.Headers.Add("X-Api-Key", ApiTestFixture.ApiKey);
        // Deliberately no X-Admin-Api-Key header.

        HttpResponseMessage response = await _fixture.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_WithAnInvalidAdminKey_IsForbidden()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/lists/refresh")
        {
            Content = JsonContent.Create<object?>(null),
        };
        request.Headers.Add("X-Api-Key", ApiTestFixture.ApiKey);
        request.Headers.Add("X-Admin-Api-Key", "not-the-right-admin-key");

        HttpResponseMessage response = await _fixture.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
