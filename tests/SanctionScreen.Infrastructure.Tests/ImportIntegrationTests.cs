using Dapper;
using Microsoft.Data.SqlClient;
using SanctionScreen.Infrastructure.Import;
using SanctionScreen.Infrastructure.Repositories;
using SanctionScreen.Matching;

namespace SanctionScreen.Infrastructure.Tests;

/// <summary>
/// End-to-end proof, against a real SQL Server 2022 container
/// (<see cref="ImportTestFixture"/> starts it once and imports the synthetic
/// list once, shared across every test here via <c>IClassFixture</c>), that:
/// the numbered migrations in database/migrations/ apply cleanly; the
/// synthetic sample list imports atomically (staging -> merge); Arabic-script
/// text written through the import round-trips exactly; and
/// usp_GetCandidatesByPhoneticKeys returns sensible candidates for a name
/// that appears (in several transliterations) in the imported data.
/// </summary>
public sealed class ImportIntegrationTests : IClassFixture<ImportTestFixture>
{
    private readonly ImportTestFixture _fixture;

    public ImportIntegrationTests(ImportTestFixture fixture)
    {
        _fixture = fixture;
    }

    private string ConnectionString => _fixture.ConnectionString;
    private ImportResult ImportResult => _fixture.ImportResult;

    [Fact]
    public void Import_ReportsExpectedCountsForTheSyntheticList()
    {
        Assert.Equal("SYNTHETIC", ImportResult.SourceList);
        Assert.Equal(50, ImportResult.EntityCount);
        Assert.True(ImportResult.AliasCount > 0);
        Assert.True(ImportResult.TokenCount > ImportResult.EntityCount); // at least the primary-name tokens, plus alias tokens
    }

    [Fact]
    public async Task Import_LandsAllFiftyEntitiesInTheLiveTable()
    {
        await using var connection = new SqlConnection(ConnectionString);
        int count = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.SanctionedEntity WHERE SourceList = N'SYNTHETIC'");

        Assert.Equal(50, count);
    }

    [Fact]
    public async Task Import_PreservesTheEntityTypeMix()
    {
        await using var connection = new SqlConnection(ConnectionString);
        var counts = (await connection.QueryAsync<(string EntityType, int Count)>(
            "SELECT EntityType, COUNT(*) AS Count FROM dbo.SanctionedEntity WHERE SourceList = N'SYNTHETIC' GROUP BY EntityType"))
            .ToDictionary(x => x.EntityType, x => x.Count);

        Assert.Equal(35, counts["Person"]);
        Assert.Equal(10, counts["Company"]);
        Assert.Equal(3, counts["Vessel"]);
        Assert.Equal(2, counts["Aircraft"]);
    }

    [Fact]
    public async Task Import_RoundTripsArabicScriptPrimaryNameExactly()
    {
        await using var connection = new SqlConnection(ConnectionString);
        string? primaryName = await connection.ExecuteScalarAsync<string?>(
            "SELECT PrimaryName FROM dbo.SanctionedEntity WHERE SourceList = N'SYNTHETIC' AND SourceId = N'SYN-001'");

        Assert.Equal("محمد الرشيدي", primaryName);
    }

    [Fact]
    public async Task Import_RoundTripsArabicScriptAcrossSeveralEntities()
    {
        await using var connection = new SqlConnection(ConnectionString);
        int arabicPrimaryNameCount = await connection.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*) FROM dbo.SanctionedEntity
            WHERE SourceList = N'SYNTHETIC' AND PrimaryName LIKE N'%[ء-ي]%'
            """);

        Assert.Equal(6, arabicPrimaryNameCount);
    }

    [Fact]
    public async Task Import_AtomicMergeRecordsASucceededListImportRun()
    {
        await using var connection = new SqlConnection(ConnectionString);
        var run = await connection.QuerySingleAsync<(string Status, int? RecordCount)>(
            "SELECT TOP (1) Status, RecordCount FROM dbo.ListImportRun WHERE Id = @Id",
            new { Id = ImportResult.ImportRunId });

        Assert.Equal("Succeeded", run.Status);
        Assert.Equal(50, run.RecordCount);
    }

    [Fact]
    public async Task Import_PopulatesEntityAttributesForSomeButNotAllPersons()
    {
        await using var connection = new SqlConnection(ConnectionString);
        int withAttributes = await connection.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(DISTINCT e.Id)
            FROM dbo.SanctionedEntity e
            JOIN dbo.EntityAttribute a ON a.EntityId = e.Id
            WHERE e.SourceList = N'SYNTHETIC'
            """);

        Assert.True(withAttributes > 0, "expected at least some entities to carry EntityAttribute rows");
        Assert.True(withAttributes < 50, "expected at least some entities to deliberately omit EntityAttribute rows");
    }

    [Fact]
    public async Task NameTokens_HaveThePhoneticKeyIndexPopulated()
    {
        await using var connection = new SqlConnection(ConnectionString);
        int tokenCount = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.NameToken");
        int distinctKeys = await connection.ExecuteScalarAsync<int>("SELECT COUNT(DISTINCT PhoneticKey) FROM dbo.NameToken");

        Assert.True(tokenCount > 0);
        Assert.True(distinctKeys > 0);
        Assert.True(distinctKeys <= tokenCount);
    }

    [Fact]
    public async Task GetCandidatesByPhoneticKeys_FindsTheMohammedEntityFromItsPhoneticKey()
    {
        // "Mohammed" is one of several transliterations attached to SYN-001
        // (whose own primary name is Arabic script, محمد الرشيدي) — this
        // proves the candidate-lookup stored procedure actually finds an
        // entity via the phonetic bucket its NameToken rows were filed
        // under, the same way the Phase 4 matching pipeline will.
        NormalizedName normalized = NormalizedNameBuilder.Build("Mohammed");
        Assert.Single(normalized.Tokens);
        string phoneticKey = PhoneticKeyGenerator.GenerateKey(normalized.Tokens[0].Primary);

        var repository = new CandidateLookupRepository(ConnectionString);
        IReadOnlyList<CandidateEntity> candidates = await repository.GetCandidatesAsync(new[] { phoneticKey });

        Assert.Contains(candidates, c => c.SourceId == "SYN-001" && c.SourceList == "SYNTHETIC");
    }

    [Fact]
    public async Task GetCandidatesByPhoneticKeys_RespectsTheMaxResultsCap()
    {
        // A key common enough to match many of the synthetic entities' first
        // tokens, to prove @MaxResults actually caps the result set rather
        // than just being accepted and ignored.
        NormalizedName normalized = NormalizedNameBuilder.Build("Al");
        string phoneticKey = normalized.Tokens.Count > 0
            ? PhoneticKeyGenerator.GenerateKey(normalized.Tokens[0].Primary)
            : "A";

        var repository = new CandidateLookupRepository(ConnectionString);
        IReadOnlyList<CandidateEntity> uncapped = await repository.GetCandidatesAsync(new[] { phoneticKey }, maxResults: 1000);
        IReadOnlyList<CandidateEntity> capped = await repository.GetCandidatesAsync(new[] { phoneticKey }, maxResults: 1);

        Assert.True(capped.Count <= 1);
        Assert.True(uncapped.Count >= capped.Count);
    }

    [Fact]
    public async Task ScreeningAuditRepository_WritesARetrievableAuditRow()
    {
        var repository = new ScreeningAuditRepository(ConnectionString);
        long auditId = await repository.WriteAsync("Test Query Name", thresholdUsed: 0.85, resultCount: 3, topScore: 0.92, durationMs: 42);

        await using var connection = new SqlConnection(ConnectionString);
        var row = await connection.QuerySingleAsync<(string? QueryName, double ThresholdUsed, int ResultCount, double? TopScore, int DurationMs)>(
            "SELECT QueryName, ThresholdUsed, ResultCount, TopScore, DurationMs FROM dbo.ScreeningAudit WHERE Id = @Id",
            new { Id = auditId });

        Assert.Equal("Test Query Name", row.QueryName);
        Assert.Equal(0.85, row.ThresholdUsed);
        Assert.Equal(3, row.ResultCount);
        Assert.Equal(0.92, row.TopScore);
        Assert.Equal(42, row.DurationMs);
    }

    [Fact]
    public async Task Import_IsIdempotentWhenRunTwice()
    {
        // Re-running the same import must leave exactly one copy of each
        // entity behind (full delete-and-reinsert per source list), not
        // duplicate rows — proving usp_MergeStagedImport's "replace this
        // source list's rows" semantics actually hold.
        var source = new SyntheticCsvListSource(Path.Combine(AppContext.BaseDirectory, "TestData", "synthetic-list.csv"));
        var importer = new ListImporter(ConnectionString);
        await importer.ImportAsync(source);

        await using var connection = new SqlConnection(ConnectionString);
        int count = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.SanctionedEntity WHERE SourceList = N'SYNTHETIC'");
        int tokenCount = await connection.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*) FROM dbo.NameToken nt
            JOIN dbo.SanctionedEntity e ON e.Id = nt.EntityId
            WHERE e.SourceList = N'SYNTHETIC'
            """);

        Assert.Equal(50, count);
        Assert.Equal(ImportResult.TokenCount, tokenCount);
    }
}
