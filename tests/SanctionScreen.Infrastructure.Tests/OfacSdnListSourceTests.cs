using System.Net;
using SanctionScreen.Domain.Entities;
using SanctionScreen.Infrastructure.Import;

namespace SanctionScreen.Infrastructure.Tests;

/// <summary>
/// Tests <see cref="OfacSdnListSource"/>'s parsing/mapping logic against
/// small local fixture files shaped like OFAC's real flat CSV export
/// (verified by hand against a live download during development — see
/// docs/DECISIONS.md) rather than the live network endpoint, so this suite
/// runs with zero internet access, same as the rest of the project.
/// </summary>
public sealed class OfacSdnListSourceTests
{
    private static OfacSdnListSource CreateSource()
    {
        string sdnCsv = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "fixture-sdn.csv"));
        string altCsv = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "fixture-alt.csv"));

        var handler = new FixtureHttpMessageHandler(sdnCsv, altCsv);
        var httpClient = new HttpClient(handler);
        var options = new OfacImportOptions
        {
            SdnCsvUrl = "https://example.invalid/sdn.csv",
            AltCsvUrl = "https://example.invalid/alt.csv",
        };

        return new OfacSdnListSource(httpClient, options);
    }

    [Fact]
    public async Task ReadAsync_ParsesEveryRowInTheFixture()
    {
        var entities = await CreateSource().ReadAsync();
        Assert.Equal(5, entities.Count);
    }

    [Fact]
    public async Task ReadAsync_MapsSdnTypeToEntityKindCorrectly()
    {
        var entities = await CreateSource().ReadAsync();
        var bySourceId = entities.ToDictionary(e => e.SourceId);

        Assert.Equal(EntityKind.Person, bySourceId["9001"].EntityType);   // "individual"
        Assert.Equal(EntityKind.Company, bySourceId["9002"].EntityType);  // blank/-0- -> Company
        Assert.Equal(EntityKind.Vessel, bySourceId["9003"].EntityType);
        Assert.Equal(EntityKind.Aircraft, bySourceId["9004"].EntityType);
        Assert.Equal(EntityKind.Person, bySourceId["9005"].EntityType);
    }

    [Fact]
    public async Task ReadAsync_TreatsThePlaceholderAsNull()
    {
        var entities = await CreateSource().ReadAsync();
        var fictionalExports = entities.Single(e => e.SourceId == "9002");

        Assert.Null(fictionalExports.Remarks);
    }

    [Fact]
    public async Task ReadAsync_JoinsAliasesFromAltCsvByEntNum()
    {
        var entities = await CreateSource().ReadAsync();
        var testov = entities.Single(e => e.SourceId == "9001");

        Assert.Equal(2, testov.Aliases.Count);
        Assert.Contains(testov.Aliases, a => a.AliasName == "TESTOV, Boriss F." && a.AliasType == "aka");
        Assert.Contains(testov.Aliases, a => a.AliasName == "TESTOFF, Boris" && a.AliasType == "f.k.a.");

        var fictionalExports = entities.Single(e => e.SourceId == "9002");
        Assert.Single(fictionalExports.Aliases);

        var noAliasEntity = entities.Single(e => e.SourceId == "9003");
        Assert.Empty(noAliasEntity.Aliases);
    }

    [Fact]
    public async Task ReadAsync_ExtractsBestEffortDobAndPobFromRemarksForPersons()
    {
        var entities = await CreateSource().ReadAsync();
        var testov = entities.Single(e => e.SourceId == "9001");

        Assert.Single(testov.Attributes);
        Assert.Equal(new DateOnly(1970, 3, 15), testov.Attributes[0].DateOfBirth);
        Assert.Equal("Testland", testov.Attributes[0].PlaceOfBirth);
        Assert.Null(testov.Attributes[0].Nationality);
    }

    [Fact]
    public async Task ReadAsync_DoesNotFabricateAttributesWhenRemarksHasNoDobOrPob()
    {
        var entities = await CreateSource().ReadAsync();
        var sampleworth = entities.Single(e => e.SourceId == "9005");

        Assert.Empty(sampleworth.Attributes);
    }

    [Fact]
    public async Task ReadAsync_RequestsBothUrlsWithTheConfiguredUserAgent()
    {
        string sdnCsv = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "fixture-sdn.csv"));
        string altCsv = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "fixture-alt.csv"));
        var handler = new FixtureHttpMessageHandler(sdnCsv, altCsv);
        var httpClient = new HttpClient(handler);
        var options = new OfacImportOptions
        {
            SdnCsvUrl = "https://example.invalid/sdn.csv",
            AltCsvUrl = "https://example.invalid/alt.csv",
            UserAgent = "SanctionScreen-Test/1.0",
        };

        await new OfacSdnListSource(httpClient, options).ReadAsync();

        Assert.Equal(2, handler.RequestsSeen.Count);
        Assert.All(handler.RequestsSeen, request => Assert.Equal("SanctionScreen-Test/1.0", request.Headers.UserAgent.ToString()));
    }

    /// <summary>Serves fixture CSV content for the two configured URLs instead of calling the network.</summary>
    private sealed class FixtureHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _sdnCsv;
        private readonly string _altCsv;

        public List<HttpRequestMessage> RequestsSeen { get; } = new();

        public FixtureHttpMessageHandler(string sdnCsv, string altCsv)
        {
            _sdnCsv = sdnCsv;
            _altCsv = altCsv;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestsSeen.Add(request);
            string body = request.RequestUri!.AbsoluteUri.Contains("alt.csv") ? _altCsv : _sdnCsv;
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
            return Task.FromResult(response);
        }
    }
}
