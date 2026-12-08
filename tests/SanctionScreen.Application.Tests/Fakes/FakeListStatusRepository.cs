using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Application.Tests.Fakes;

public sealed class FakeListStatusRepository : IListStatusRepository
{
    private readonly IReadOnlyList<ListStatusEntry> _entries;

    public FakeListStatusRepository(IReadOnlyList<ListStatusEntry> entries)
    {
        _entries = entries;
    }

    public Task<IReadOnlyList<ListStatusEntry>> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_entries);
    }
}
