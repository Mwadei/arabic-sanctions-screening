namespace SanctionScreen.Domain.Entities;

public enum ImportRunStatus
{
    Started,
    Succeeded,
    Failed,
}

/// <summary>Maps to the <c>ListImportRun</c> table: one row per list-import attempt.</summary>
public sealed class ListImportRun
{
    public long Id { get; set; }

    /// <summary>Which list this run imported, e.g. "OFAC-SDN", "SYNTHETIC".</summary>
    public string SourceList { get; set; } = string.Empty;

    public ImportRunStatus Status { get; set; } = ImportRunStatus.Started;

    /// <summary>Number of entities imported, set once the run finishes successfully.</summary>
    public int? RecordCount { get; set; }

    public DateTime StartedAtUtc { get; set; }

    public DateTime? FinishedAtUtc { get; set; }

    public string? ErrorMessage { get; set; }
}
