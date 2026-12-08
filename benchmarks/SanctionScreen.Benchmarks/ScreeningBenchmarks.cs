using BenchmarkDotNet.Attributes;
using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Options;
using SanctionScreen.Application.Screening;
using SanctionScreen.Infrastructure.Repositories;

namespace SanctionScreen.Benchmarks;

/// <summary>
/// A full, realistic screening call — phonetic-key candidate lookup, alias/
/// attribute fetch, scoring every candidate, ranking, and an audit-row write —
/// against the long-lived <c>docker compose</c> SQL Server instance already
/// holding the full ~19,568-entity real OFAC-SDN import alongside the
/// synthetic list (started separately via <c>docker compose up -d sql-server</c>;
/// this benchmark does not start or manage that container itself). Run this
/// one against <see cref="MatchingEngineBenchmarks"/> to tell apart how much
/// of a real screening call's latency is network/database time versus pure
/// CPU time in the matching engine itself — see docs/benchmark-results.md.
///
/// Every invocation calls the exact same <see cref="NameScreeningEngine"/>
/// the live API uses — the same repositories, the same stored procedures,
/// the same migration-005 per-phonetic-key candidate cap — so these numbers
/// describe the real production code path, not a simplified stand-in.
/// </summary>
[MemoryDiagnoser]
public class ScreeningBenchmarks
{
    // Matches docker-compose.yml's own committed (local-dev-only, throwaway)
    // credentials, already public in this repository — see docs/PLAN.md's
    // own manual-run instructions, which show this exact connection string.
    // Override with SANCTIONSCREEN_BENCHMARK_CONNECTION for any other setup.
    private const string DefaultConnectionString =
        "Server=localhost,1433;Database=SanctionScreen;User Id=sa;Password=DevOnly_Pa55word!;TrustServerCertificate=True;";

    // A Latin transliteration of SYN-001 (محمد الرشيدي) deliberately chosen to
    // collide with OFAC's own large "mohamed"-pattern phonetic bucket — the
    // realistic, worst-case candidate-pool shape this phase's migration 005
    // fix targets, not a name with no real candidates to score at all.
    private const string QueryName = "Mohamad Al Rashidi";

    private NameScreeningEngine _engine = null!;

    [GlobalSetup]
    public void Setup()
    {
        string connectionString = Environment.GetEnvironmentVariable("SANCTIONSCREEN_BENCHMARK_CONNECTION")
            ?? DefaultConnectionString;

        ICandidateLookupRepository candidateLookupRepository = new CandidateLookupRepository(connectionString);
        ICandidateDetailRepository candidateDetailRepository = new CandidateDetailRepository(connectionString);
        IScreeningAuditRepository auditRepository = new ScreeningAuditRepository(connectionString);
        var options = new ScreeningApiOptions();

        _engine = new NameScreeningEngine(candidateLookupRepository, candidateDetailRepository, auditRepository, options);
    }

    [Benchmark(Description = "Screen one name against the full candidate pool (real DB: ~19,568 OFAC + 50 synthetic entities)")]
    public async Task<ScreeningResult> ScreenOneNameAgainstTheFullCandidatePool()
    {
        return await _engine.ScreenAsync(
            QueryName, threshold: 0.85, entityType: null, dateOfBirth: null, nationality: null, maxResults: 10,
            cancellationToken: CancellationToken.None);
    }
}
