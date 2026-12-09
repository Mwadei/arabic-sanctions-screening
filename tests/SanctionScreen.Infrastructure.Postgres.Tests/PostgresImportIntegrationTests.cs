using Dapper;
using Npgsql;
using SanctionScreen.Infrastructure.Import;
using SanctionScreen.Infrastructure.Postgres.Import;
using SanctionScreen.Infrastructure.Postgres.Repositories;
using SanctionScreen.Matching;

namespace SanctionScreen.Infrastructure.Postgres.Tests;

/// <summary>
/// End-to-end proof, against a real PostgreSQL container
/// (<see cref="PostgresImportTestFixture"/> starts it once and imports the
/// synthetic list once, shared across every test here via
/// <c>IClassFixture</c>), that the PostgreSQL data-access path is correct:
/// the numbered migrations in database/migrations-postgres/ apply cleanly;
/// the synthetic sample list imports atomically (staging -> merge, the same
/// as the SQL Server path); Arabic-script text written through the import
/// round-trips exactly; and get_candidates_by_phonetic_keys's per-phonetic-
/// key cap (the PostgreSQL equivalent of SQL Server migration 005's fix)
/// actually holds.
///
/// Deliberately leaner than
/// <c>SanctionScreen.Infrastructure.Tests.ImportIntegrationTests</c> — this
/// proves the PostgreSQL data layer is correct and the per-key-cap behavior
/// is preserved, not every single scenario the SQL Server suite covers (see
/// the brief this phase was built against: "doesn't need to be as exhaustive
/// as the SQL Server suite").
/// </summary>
public sealed class PostgresImportIntegrationTests : IClassFixture<PostgresImportTestFixture>
{
    private readonly PostgresImportTestFixture _fixture;

    public PostgresImportIntegrationTests(PostgresImportTestFixture fixture)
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
        await using var connection = new NpgsqlConnection(ConnectionString);
        int count = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM sanctioned_entity WHERE source_list = 'SYNTHETIC'");

        Assert.Equal(50, count);
    }

    [Fact]
    public async Task Import_PreservesTheEntityTypeMix()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        var counts = (await connection.QueryAsync<(string EntityType, int Count)>(
            "SELECT entity_type, COUNT(*) AS count FROM sanctioned_entity WHERE source_list = 'SYNTHETIC' GROUP BY entity_type"))
            .ToDictionary(x => x.EntityType, x => x.Count);

        Assert.Equal(35, counts["Person"]);
        Assert.Equal(10, counts["Company"]);
        Assert.Equal(3, counts["Vessel"]);
        Assert.Equal(2, counts["Aircraft"]);
    }

    [Fact]
    public async Task Import_RoundTripsArabicScriptPrimaryNameExactly()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        string? primaryName = await connection.ExecuteScalarAsync<string?>(
            "SELECT primary_name FROM sanctioned_entity WHERE source_list = 'SYNTHETIC' AND source_id = 'SYN-001'");

        Assert.Equal("محمد الرشيدي", primaryName);
    }

    [Fact]
    public async Task Import_RoundTripsArabicScriptAcrossSeveralEntities()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        int arabicPrimaryNameCount = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM sanctioned_entity WHERE source_list = 'SYNTHETIC' AND primary_name ~ '[ء-ي]'");

        Assert.Equal(6, arabicPrimaryNameCount);
    }

    [Fact]
    public async Task Import_AtomicMergeRecordsASucceededListImportRun()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        var run = await connection.QuerySingleAsync<(string Status, int? RecordCount)>(
            "SELECT status, record_count FROM list_import_run WHERE id = @Id",
            new { Id = ImportResult.ImportRunId });

        Assert.Equal("Succeeded", run.Status);
        Assert.Equal(50, run.RecordCount);
    }

    [Fact]
    public async Task NameTokens_HaveThePhoneticKeyIndexPopulated()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        int tokenCount = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM name_token");
        int distinctKeys = await connection.ExecuteScalarAsync<int>("SELECT COUNT(DISTINCT phonetic_key) FROM name_token");

        Assert.True(tokenCount > 0);
        Assert.True(distinctKeys > 0);
        Assert.True(distinctKeys <= tokenCount);
    }

    [Fact]
    public async Task GetCandidatesByPhoneticKeys_FindsTheMohammedEntityFromItsPhoneticKey()
    {
        // "Mohammed" is one of several transliterations attached to SYN-001
        // (whose own primary name is Arabic script, محمد الرشيدي) — proves
        // get_candidates_by_phonetic_keys actually finds an entity via the
        // phonetic bucket its name_token rows were filed under.
        NormalizedName normalized = NormalizedNameBuilder.Build("Mohammed");
        Assert.Single(normalized.Tokens);
        string phoneticKey = PhoneticKeyGenerator.GenerateKey(normalized.Tokens[0].Primary);

        var repository = new CandidateLookupRepository(ConnectionString);
        var candidates = await repository.GetCandidatesAsync(new[] { phoneticKey });

        Assert.Contains(candidates, c => c.SourceId == "SYN-001" && c.SourceList == "SYNTHETIC");
    }

    [Fact]
    public async Task GetCandidatesByPhoneticKeys_PerKeyCapGivesARareKeyItsOwnBudgetEvenWhenAPopularKeyIsSwamped()
    {
        // The PostgreSQL equivalent of
        // SanctionScreen.Infrastructure.Tests.ImportIntegrationTests's own
        // test of the same name: reproduces (and proves the preserved fix
        // for) the candidate-pool-starvation shape SQL Server migration 005
        // fixed — a screening call generates one phonetic key per name
        // token, and a target entity reachable via TWO keys (one essentially
        // unique to it, one shared by hundreds of decoys) must still be
        // found when both keys are requested together, the same way the real
        // screening pipeline requests every one of a name's tokens' keys in
        // a single call. get_candidates_by_phonetic_keys
        // (database/migrations-postgres/003_create_functions.sql) caps
        // PER REQUESTED KEY via the same ROW_NUMBER() OVER (PARTITION BY ...)
        // window function as the SQL Server fix, so the rare key's budget is
        // never consumed by the popular key's decoys.
        const string popularKey = "ZZPOPUL";
        const string rareKey = "ZZRAREX";
        const string sourceList = "STARVETEST";
        const int decoyCount = 205;

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();

        for (int i = 0; i < decoyCount; i++)
        {
            long decoyId = await InsertEntityAsync(connection, sourceList, $"DECOY-{i:000}", $"Decoy Person {i}");
            await InsertNameTokenAsync(connection, decoyId, $"decoy{i}", popularKey, tokenOrder: 0);
        }

        long targetId = await InsertEntityAsync(connection, sourceList, "TARGET-STARVED", "Popular Rareword");
        await InsertNameTokenAsync(connection, targetId, "popular", popularKey, tokenOrder: 0);
        await InsertNameTokenAsync(connection, targetId, "rareword", rareKey, tokenOrder: 1);

        var repository = new CandidateLookupRepository(ConnectionString);

        // Sanity check on the test's own setup: requesting ONLY the popular
        // key still starves the target (206 entities compete for that one
        // key's 200-per-key budget) — a per-key cap still caps that one key,
        // an accepted, documented limit (same as the SQL Server fix), not
        // something this test expects to be rescued by itself.
        var popularKeyOnly = await repository.GetCandidatesAsync(new[] { popularKey });
        Assert.DoesNotContain(popularKeyOnly, c => c.SourceId == "TARGET-STARVED");

        // Requesting both keys together — exactly what NameScreeningEngine
        // does for a real multi-token name — now surfaces the target via the
        // rare key's own, unswamped budget, regardless of how many entities
        // compete for the popular key.
        var bothKeys = await repository.GetCandidatesAsync(new[] { popularKey, rareKey });
        Assert.Contains(bothKeys, c => c.SourceId == "TARGET-STARVED" && c.SourceList == sourceList);
    }

    private static async Task<long> InsertEntityAsync(NpgsqlConnection connection, string sourceList, string sourceId, string primaryName)
    {
        return await connection.ExecuteScalarAsync<long>(
            """
            INSERT INTO sanctioned_entity (source_list, source_id, entity_type, primary_name)
            VALUES (@SourceList, @SourceId, 'Person', @PrimaryName)
            RETURNING id
            """,
            new { SourceList = sourceList, SourceId = sourceId, PrimaryName = primaryName });
    }

    private static Task InsertNameTokenAsync(NpgsqlConnection connection, long entityId, string tokenText, string phoneticKey, int tokenOrder)
    {
        return connection.ExecuteAsync(
            """
            INSERT INTO name_token (entity_id, token_text, phonetic_key, token_order, is_connector)
            VALUES (@EntityId, @TokenText, @PhoneticKey, @TokenOrder, FALSE)
            """,
            new { EntityId = entityId, TokenText = tokenText, PhoneticKey = phoneticKey, TokenOrder = tokenOrder });
    }

    [Fact]
    public async Task ScreeningAuditRepository_WritesARetrievableAuditRow()
    {
        var repository = new ScreeningAuditRepository(ConnectionString);
        long auditId = await repository.WriteAsync("Test Query Name", thresholdUsed: 0.85, resultCount: 3, topScore: 0.92, durationMs: 42);

        await using var connection = new NpgsqlConnection(ConnectionString);
        var row = await connection.QuerySingleAsync<(string? QueryName, double ThresholdUsed, int ResultCount, double? TopScore, int DurationMs)>(
            "SELECT query_name, threshold_used, result_count, top_score, duration_ms FROM screening_audit WHERE id = @Id",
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
        // duplicate rows — proving merge_staged_import's "replace this
        // source list's rows" semantics actually hold, and that the
        // guaranteed-sequential DELETE-then-INSERT inside that PL/pgSQL
        // function (see 003_create_functions.sql's comment) really does
        // avoid any race between them.
        var source = new SyntheticCsvListSource(Path.Combine(AppContext.BaseDirectory, "TestData", "synthetic-list.csv"));
        var importer = new PostgresListImporter(ConnectionString);
        await importer.ImportAsync(source);

        await using var connection = new NpgsqlConnection(ConnectionString);
        int count = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM sanctioned_entity WHERE source_list = 'SYNTHETIC'");
        int tokenCount = await connection.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(*) FROM name_token nt
            JOIN sanctioned_entity e ON e.id = nt.entity_id
            WHERE e.source_list = 'SYNTHETIC'
            """);

        Assert.Equal(50, count);
        Assert.Equal(ImportResult.TokenCount, tokenCount);
    }
}
