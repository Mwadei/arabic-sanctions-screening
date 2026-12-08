namespace SanctionScreen.Domain.Entities;

/// <summary>Maps to the <c>ScreeningAudit</c> table: one row per screening call.</summary>
public sealed class ScreeningAudit
{
    public long Id { get; set; }

    public DateTime RequestedAtUtc { get; set; }

    /// <summary>The name that was screened, kept for audit/replay purposes.</summary>
    public string? QueryName { get; set; }

    public double ThresholdUsed { get; set; }

    public int ResultCount { get; set; }

    public double? TopScore { get; set; }

    public int DurationMs { get; set; }
}
