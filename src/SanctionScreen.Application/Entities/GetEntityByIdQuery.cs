using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Application.Entities;

public sealed record GetEntityByIdQuery(long Id) : IQuery<EntityDetail?>;

public sealed class GetEntityByIdQueryHandler : IQueryHandler<GetEntityByIdQuery, EntityDetail?>
{
    private readonly IEntityRepository _entityRepository;

    public GetEntityByIdQueryHandler(IEntityRepository entityRepository)
    {
        _entityRepository = entityRepository;
    }

    public Task<EntityDetail?> HandleAsync(GetEntityByIdQuery query, CancellationToken cancellationToken)
    {
        if (query.Id <= 0)
        {
            throw new ScreeningValidationException("id", "Entity id must be a positive integer.");
        }

        return _entityRepository.GetByIdAsync(query.Id, cancellationToken);
    }
}
