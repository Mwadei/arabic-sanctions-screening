using System.Net;
using System.Net.Http.Json;
using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Screening;

namespace SanctionScreen.Api.IntegrationTests;

/// <summary>End-to-end proof of <c>GET /api/v1/entities/{id}</c>.</summary>
[Collection("Api collection")]
public sealed class EntitiesEndpointTests
{
    private readonly ApiTestFixture _fixture;

    public EntitiesEndpointTests(ApiTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task GetById_ReturnsFullDetailForAKnownSyntheticEntity()
    {
        // Finds SYN-001's real database id via a screening call rather than
        // hardcoding an identity value, since this fixture's container gets
        // a fresh database (and so fresh auto-generated ids) every test run.
        long entityId = await FindSyn001IdAsync();

        HttpResponseMessage response = await _fixture.Client.GetAsync($"/api/v1/entities/{entityId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        EntityDetail? detail = await response.Content.ReadFromJsonAsync<EntityDetail>(TestJson.Options);

        Assert.NotNull(detail);
        Assert.Equal("SYNTHETIC", detail!.SourceList);
        Assert.Equal("SYN-001", detail.SourceId);
        Assert.Equal("محمد الرشيدي", detail.PrimaryName);
        Assert.NotEmpty(detail.Aliases);
        Assert.Contains(detail.Aliases, a => a.AliasName == "Mohammed Al-Rashidi");
    }

    [Fact]
    public async Task GetById_ReturnsNotFoundForAnIdThatDoesNotExist()
    {
        HttpResponseMessage response = await _fixture.Client.GetAsync("/api/v1/entities/999999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<long> FindSyn001IdAsync()
    {
        var request = new { name = "Mohamad Al Rashidi", threshold = 0.85 };
        HttpResponseMessage response = await _fixture.Client.PostAsJsonAsync("/api/v1/screening/name", request);
        ScreeningResult? result = await response.Content.ReadFromJsonAsync<ScreeningResult>(TestJson.Options);

        ScreeningMatch? match = result!.Matches.FirstOrDefault(m => m.SourceId == "SYN-001");
        Assert.NotNull(match);
        return match!.EntityId;
    }
}
