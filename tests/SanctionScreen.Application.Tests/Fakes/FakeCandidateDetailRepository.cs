using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Application.Tests.Fakes;

public sealed class FakeCandidateDetailRepository : ICandidateDetailRepository
{
    private readonly IReadOnlyDictionary<long, CandidateDetail> _details;

    public FakeCandidateDetailRepository(IReadOnlyDictionary<long, CandidateDetail> details)
    {
        _details = details;
    }

    public Task<IReadOnlyDictionary<long, CandidateDetail>> GetDetailsAsync(
        IEnumerable<long> entityIds, CancellationToken cancellationToken = default)
    {
        var result = entityIds
            .Where(_details.ContainsKey)
            .ToDictionary(id => id, id => _details[id]) as IReadOnlyDictionary<long, CandidateDetail>;

        return Task.FromResult(result);
    }
}
