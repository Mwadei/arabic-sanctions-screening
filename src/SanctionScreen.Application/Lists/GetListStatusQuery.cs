using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Application.Lists;

public sealed record GetListStatusQuery : IQuery<IReadOnlyList<ListStatusEntry>>;

public sealed class GetListStatusQueryHandler : IQueryHandler<GetListStatusQuery, IReadOnlyList<ListStatusEntry>>
{
    private readonly IListStatusRepository _listStatusRepository;

    public GetListStatusQueryHandler(IListStatusRepository listStatusRepository)
    {
        _listStatusRepository = listStatusRepository;
    }

    public Task<IReadOnlyList<ListStatusEntry>> HandleAsync(GetListStatusQuery query, CancellationToken cancellationToken)
    {
        return _listStatusRepository.GetStatusAsync(cancellationToken);
    }
}
