using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Application.Tests.Fakes;

public sealed class FakeScreeningAuditRepository : IScreeningAuditRepository
{
    public sealed record WrittenAudit(string? QueryName, double ThresholdUsed, int ResultCount, double? TopScore, int DurationMs);

    public List<WrittenAudit> WrittenAudits { get; } = new();

    public Task<long> WriteAsync(
        string? queryName, double thresholdUsed, int resultCount, double? topScore, int durationMs,
        CancellationToken cancellationToken = default)
    {
        WrittenAudits.Add(new WrittenAudit(queryName, thresholdUsed, resultCount, topScore, durationMs));
        return Task.FromResult((long)WrittenAudits.Count);
    }
}
