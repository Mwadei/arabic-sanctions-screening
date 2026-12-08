using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Import;

/// <summary>
/// Implements Phase 4's <see cref="IListImportService"/> by wrapping the
/// Phase 3 <see cref="ListImporter"/> and its two <see cref="IListSource"/>s
/// — this is the "proper trigger" for a list import <c>docs/PLAN.md</c> said
/// Phase 4 would add, replacing the "run this code by hand" instructions
/// there with a real admin API route.
/// </summary>
public sealed class ListImportService : IListImportService
{
    private readonly string _connectionString;
    private readonly string _syntheticCsvPath;
    private readonly OfacImportOptions _ofacOptions;
    private readonly HttpClient _httpClient;

    public ListImportService(string connectionString, string syntheticCsvPath, OfacImportOptions ofacOptions, HttpClient httpClient)
    {
        _connectionString = connectionString;
        _syntheticCsvPath = syntheticCsvPath;
        _ofacOptions = ofacOptions;
        _httpClient = httpClient;
    }

    public async Task<ImportSummary> RefreshAsync(string? source, CancellationToken cancellationToken = default)
    {
        IListSource listSource = string.Equals(source, "ofac", StringComparison.OrdinalIgnoreCase)
            ? new OfacSdnListSource(_httpClient, _ofacOptions)
            : new SyntheticCsvListSource(_syntheticCsvPath);

        var importer = new ListImporter(_connectionString);
        ImportResult result = await importer.ImportAsync(listSource, cancellationToken);

        return new ImportSummary(result.ImportRunId, result.SourceList, result.EntityCount, result.AliasCount, result.TokenCount);
    }
}
