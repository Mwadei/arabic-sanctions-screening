using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Application.Tests.Fakes;

/// <summary>
/// In-memory stand-in for the real Dapper-backed candidate lookup: returns
/// whatever fixed candidate list the test configured, regardless of which
/// phonetic keys were asked for — good enough for handler-level tests, which
/// exercise real scoring/validation logic but don't need a real phonetic-key
/// index (that's proven against a real database in SanctionScreen.Infrastructure.Tests).
/// </summary>
public sealed class FakeCandidateLookupRepository : ICandidateLookupRepository
{
    private readonly IReadOnlyList<CandidateMatch> _candidates;

    public FakeCandidateLookupRepository(IReadOnlyList<CandidateMatch> candidates)
    {
        _candidates = candidates;
    }

    public IReadOnlyList<string>? LastRequestedPhoneticKeys { get; private set; }

    public Task<IReadOnlyList<CandidateMatch>> GetCandidatesAsync(
        IEnumerable<string> phoneticKeys, int maxResults, CancellationToken cancellationToken = default)
    {
        LastRequestedPhoneticKeys = phoneticKeys.ToList();
        return Task.FromResult(_candidates.Take(maxResults).ToList() as IReadOnlyList<CandidateMatch>);
    }
}
