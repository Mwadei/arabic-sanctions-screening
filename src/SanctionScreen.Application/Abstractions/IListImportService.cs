namespace SanctionScreen.Application.Abstractions;

public sealed record ImportSummary(long ImportRunId, string SourceList, int EntityCount, int AliasCount, int TokenCount);

/// <summary>
/// Re-runs the Phase 3 list importer on demand — the admin-only
/// <c>POST /api/v1/lists/refresh</c> route. Implemented in
/// <c>SanctionScreen.Infrastructure</c>, which owns <c>ListImporter</c> and
/// the concrete <c>IListSource</c>s (<c>SyntheticCsvListSource</c>,
/// <c>OfacSdnListSource</c>); Application only knows this interface, so it
/// never needs to reference CsvHelper, HttpClient, or any other
/// Infrastructure-level concern directly.
/// </summary>
public interface IListImportService
{
    /// <param name="source">
    /// Which list to refresh: "synthetic" (default — no internet required,
    /// the fixture list this project's own tests/examples rely on) or "ofac"
    /// (downloads the real, much larger OFAC SDN list — see docs/DECISIONS.md
    /// for why this is opt-in rather than the default).
    /// </param>
    Task<ImportSummary> RefreshAsync(string? source, CancellationToken cancellationToken = default);
}
