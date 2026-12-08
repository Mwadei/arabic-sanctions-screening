namespace SanctionScreen.Application.Abstractions;

/// <summary>Records one screening call (one input name against the list) — see <c>usp_WriteScreeningAudit</c>.</summary>
public interface IScreeningAuditRepository
{
    Task<long> WriteAsync(
        string? queryName, double thresholdUsed, int resultCount, double? topScore, int durationMs,
        CancellationToken cancellationToken = default);
}
