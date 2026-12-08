namespace SanctionScreen.Application.Abstractions;

/// <summary>The most recent import run for one source list — see <c>usp_GetListStatus</c>.</summary>
public sealed record ListStatusEntry(
    string SourceList,
    string Status,
    int? RecordCount,
    DateTime StartedAtUtc,
    DateTime? FinishedAtUtc);

public interface IListStatusRepository
{
    Task<IReadOnlyList<ListStatusEntry>> GetStatusAsync(CancellationToken cancellationToken = default);
}
