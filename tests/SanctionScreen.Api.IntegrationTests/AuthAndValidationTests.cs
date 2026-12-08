using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;

namespace SanctionScreen.Api.IntegrationTests;

/// <summary>
/// End-to-end proof of the cross-cutting concerns every route shares: API-key
/// auth enforcement and 400 <see cref="ValidationProblemDetails"/> shaping —
/// exercised here through the real middleware pipeline rather than unit tests
/// against the handlers directly (those already exist in
/// <c>SanctionScreen.Application.Tests</c>; this proves the HTTP-layer wiring
/// around them).
/// </summary>
[Collection("Api collection")]
public sealed class AuthAndValidationTests
{
    private readonly ApiTestFixture _fixture;

    public AuthAndValidationTests(ApiTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ScreenName_WithNoApiKeyHeader_IsUnauthorized()
    {
        using HttpClient client = _fixture.CreateClientWithNoDefaultHeaders();

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/screening/name", new { name = "Anyone" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ScreenName_WithAnInvalidApiKey_IsUnauthorized()
    {
        using HttpClient client = _fixture.CreateClientWithNoDefaultHeaders();
        client.DefaultRequestHeaders.Add("X-Api-Key", "this-is-not-a-real-key");

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/screening/name", new { name = "Anyone" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ScreenName_WithAnEmptyName_ReturnsA400ValidationProblem()
    {
        // An empty/whitespace-only name never reaches NameScreeningEngine's
        // own validation at all: ScreenNameRequest.Name carries [Required],
        // and RequiredAttribute treats a blank string as missing (it trims
        // before checking length), so [ApiController]'s automatic model-state
        // validation rejects it first — see docs/DECISIONS.md's Phase 4 entry
        // on the two validation paths producing slightly different shapes.
        // This test asserts on that actual, observed shape (key "Name",
        // model-binding-cased) rather than the Application-layer one.
        HttpResponseMessage response = await _fixture.Client.PostAsJsonAsync("/api/v1/screening/name", new { name = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        ValidationProblemDetails? problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(TestJson.Options);
        Assert.NotNull(problem);
        Assert.Equal(400, problem!.Status);
        Assert.Contains(problem.Errors.Keys, key => string.Equals(key, "name", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ScreenName_WithAThresholdOutOfRange_ReturnsA400ValidationProblem()
    {
        HttpResponseMessage response = await _fixture.Client.PostAsJsonAsync(
            "/api/v1/screening/name", new { name = "Mohamad Al Rashidi", threshold = 1.5 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        ValidationProblemDetails? problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(TestJson.Options);
        Assert.NotNull(problem);
        Assert.True(problem!.Errors.ContainsKey("threshold"));
    }

    [Fact]
    public async Task ScreenName_WithAnUnrecognizedEntityType_ReturnsA400ValidationProblem()
    {
        HttpResponseMessage response = await _fixture.Client.PostAsJsonAsync(
            "/api/v1/screening/name", new { name = "Mohamad Al Rashidi", entityType = "NotARealType" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        ValidationProblemDetails? problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(TestJson.Options);
        Assert.NotNull(problem);
        Assert.True(problem!.Errors.ContainsKey("entityType"));
    }

}
