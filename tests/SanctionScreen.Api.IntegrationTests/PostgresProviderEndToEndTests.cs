using System.Net;
using System.Net.Http.Json;
using SanctionScreen.Application.Screening;
using Xunit.Abstractions;

namespace SanctionScreen.Api.IntegrationTests;

/// <summary>
/// The lean end-to-end proof the dual-provider brief asked for: the real API
/// (full HTTP pipeline — routing, auth, rate limiting, controllers, the
/// dispatcher, the real matching engine) actually boots and answers
/// correctly with <c>Database:Provider=Postgres</c>, against a real,
/// disposable PostgreSQL container (<see cref="PostgresApiTestFixture"/>) —
/// not just "the Postgres data layer in isolation" (that's what
/// <c>SanctionScreen.Infrastructure.Postgres.Tests</c> already proves) but
/// the whole stack wired together through <c>ServiceRegistration</c>'s
/// provider switch. Deliberately two tests, not a re-run of every one of
/// <see cref="ScreeningEndpointTests"/>/<see cref="HealthCheckTests"/>'s
/// cases: health green, and one real Arabic-transliteration screening call
/// that proves a match with its score and explanation, mirroring the SQL
/// Server suite's own "Abdul Rahman Al-Qahtani" case against the same
/// synthetic entity — see docs/DECISIONS.md.
/// </summary>
[Collection("Postgres Api collection")]
public sealed class PostgresProviderEndToEndTests
{
    private readonly PostgresApiTestFixture _fixture;
    private readonly ITestOutputHelper _output;

    public PostgresProviderEndToEndTests(PostgresApiTestFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    [Fact]
    public async Task Health_ReportsHealthyAgainstThePostgresTestDatabase()
    {
        // /health is not under /api/v1, so it needs no API key — using a
        // plain client (rather than the fixture's X-Api-Key-carrying one)
        // proves that directly rather than incidentally, same as
        // HealthCheckTests does for the SQL Server path.
        using HttpClient client = _fixture.CreateClientWithNoDefaultHeaders();

        HttpResponseMessage response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        Assert.Equal("Healthy", body);
    }

    [Fact]
    public async Task ScreenName_MatchesAnAlternateSpellingOfASyntheticArabicNameEndToEndAgainstPostgres()
    {
        // Same real case the SQL Server suite proves
        // (ScreeningEndpointTests.ScreenName_MatchesAnAlternateSpellingOfASyntheticArabicNameEndToEnd):
        // "Abdul Rahman Al-Qahtani" is one of SYN-003's own alternate Latin
        // transliterations (primary name Arabic script, عبدالرحمن القحطاني).
        // Run here against the exact same synthetic data, but imported into
        // PostgreSQL and served by the API with Database:Provider=Postgres —
        // proving the whole pipeline (candidate lookup via
        // get_candidates_by_phonetic_keys, candidate-detail fetch, the real
        // NameScreeningEngine, the audit write) actually works end to end on
        // this provider, not merely that it should in theory.
        var request = new { name = "Abdul Rahman Al-Qahtani", threshold = 0.85 };

        HttpResponseMessage response = await _fixture.Client.PostAsJsonAsync("/api/v1/screening/name", request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        ScreeningResult? result = await response.Content.ReadFromJsonAsync<ScreeningResult>(TestJson.Options);
        Assert.NotNull(result);
        Assert.Equal("Abdul Rahman Al-Qahtani", result!.QueryName);

        ScreeningMatch match = Assert.Single(result.Matches, m => m.SourceId == "SYN-003" && m.SourceList == "SYNTHETIC");
        _output.WriteLine($"Postgres-backed match: matchedName={match.MatchedName}, score={match.Score}, isMatch={match.IsMatch}, explanation=[{string.Join("; ", match.Explanation.Select(e => $"{e.Rule}:{e.Similarity}"))}]");
        Assert.True(match.Score >= 0.85, $"expected a score at or above the threshold, got {match.Score}");
        Assert.True(match.IsMatch);
        Assert.NotEmpty(match.Explanation);
        Assert.Contains(match.Explanation, e => !string.IsNullOrEmpty(e.Rule));
    }
}
