using BenchmarkDotNet.Attributes;
using SanctionScreen.Matching;

namespace SanctionScreen.Benchmarks;

/// <summary>
/// Pure in-memory cost of the Phase 2 matching engine: normalize + transliterate
/// + align + score one input name against one candidate name, with no I/O of
/// any kind (no database, no network) — isolates CPU time from the
/// screening-call benchmark below, which also includes real database
/// round trips over the exact same scoring work.
/// </summary>
[MemoryDiagnoser]
public class MatchingEngineBenchmarks
{
    // A representative Arabic-to-Latin transliteration pair: an input
    // spelling that is NOT a literal substring match of the candidate,
    // so the benchmark actually exercises transliteration + fuzzy token
    // alignment rather than a trivial exact-string comparison.
    private const string InputName = "Mohamad Al Rashidi";
    private const string CandidateName = "Mohammed Al-Rashidi";

    [Benchmark(Description = "Match one input name against one candidate name (normalize+transliterate+score, no I/O)")]
    public MatchResult MatchOneNameAgainstOneCandidate()
    {
        return NameMatchEngine.Match(InputName, CandidateName);
    }
}
