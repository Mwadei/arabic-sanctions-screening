using System.Net;
using System.Net.Http.Json;
using SanctionScreen.Application.Screening;

namespace SanctionScreen.Api.IntegrationTests;

/// <summary>
/// End-to-end proof, through the real HTTP pipeline (routing, auth
/// middleware, controller, dispatcher, handlers, Dapper repositories, the
/// real matching engine) against <see cref="ApiTestFixture"/>'s isolated,
/// synthetic-list-only database, that screening actually works the way a
/// caller would use it.
/// </summary>
[Collection("Api collection")]
public sealed class ScreeningEndpointTests
{
    private readonly ApiTestFixture _fixture;

    public ScreeningEndpointTests(ApiTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ScreenName_MatchesAnAlternateSpellingOfASyntheticArabicNameEndToEnd()
    {
        // "Abdul Rahman Al-Qahtani" is one of SYN-003's own alternate Latin
        // transliterations (its primary name is Arabic script, عبدالرحمن
        // القحطاني) — one of the mandatory abd-compound/definite-article
        // Phase 2 test cases, now proven through the real HTTP pipeline
        // rather than calling the matching engine directly in-process.
        var request = new { name = "Abdul Rahman Al-Qahtani", threshold = 0.85 };

        HttpResponseMessage response = await _fixture.Client.PostAsJsonAsync("/api/v1/screening/name", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        ScreeningResult? result = await response.Content.ReadFromJsonAsync<ScreeningResult>(TestJson.Options);
        Assert.NotNull(result);
        Assert.Equal("Abdul Rahman Al-Qahtani", result!.QueryName);

        ScreeningMatch match = Assert.Single(result.Matches, m => m.SourceId == "SYN-003" && m.SourceList == "SYNTHETIC");
        Assert.True(match.Score >= 0.85, $"expected a score at or above the threshold, got {match.Score}");
        Assert.True(match.IsMatch);
        Assert.NotEmpty(match.Explanation);
        Assert.Contains(match.Explanation, e => !string.IsNullOrEmpty(e.Rule));
    }

    [Fact]
    public async Task ScreenName_ReturnsNoMatchesForANameNotOnTheList()
    {
        var request = new { name = "Zzxxqq Nonexistentperson", threshold = 0.85 };

        HttpResponseMessage response = await _fixture.Client.PostAsJsonAsync("/api/v1/screening/name", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        ScreeningResult? result = await response.Content.ReadFromJsonAsync<ScreeningResult>(TestJson.Options);
        Assert.NotNull(result);
        Assert.Empty(result!.Matches);
    }

    [Fact]
    public async Task ScreenBatch_ScreensEveryNameInTheListAndReturnsOneResultPerName()
    {
        var request = new
        {
            names = new[] { "Mohamad Al Rashidi", "Zzxxqq Nonexistentperson" },
            threshold = 0.85,
        };

        HttpResponseMessage response = await _fixture.Client.PostAsJsonAsync("/api/v1/screening/batch", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        List<ScreeningResult>? results = await response.Content.ReadFromJsonAsync<List<ScreeningResult>>(TestJson.Options);
        Assert.NotNull(results);
        Assert.Equal(2, results!.Count);

        ScreeningResult first = results[0];
        Assert.Contains(first.Matches, m => m.SourceId == "SYN-001" && m.SourceList == "SYNTHETIC");

        ScreeningResult second = results[1];
        Assert.Empty(second.Matches);
    }
}
