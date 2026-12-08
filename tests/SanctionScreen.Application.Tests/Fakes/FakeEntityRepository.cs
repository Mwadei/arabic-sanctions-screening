using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Application.Tests.Fakes;

public sealed class FakeEntityRepository : IEntityRepository
{
    private readonly IReadOnlyDictionary<long, EntityDetail> _entities;

    public FakeEntityRepository(IReadOnlyDictionary<long, EntityDetail> entities)
    {
        _entities = entities;
    }

    public Task<EntityDetail?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(_entities.TryGetValue(id, out EntityDetail? entity) ? entity : null);
    }
}
