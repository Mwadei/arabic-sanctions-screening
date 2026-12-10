using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Import;

/// <summary>
/// Implements <see cref="IListImportService"/> by wrapping
/// <see cref="ListImporter"/> and its two <see cref="IListSource"/>s behind
/// a real admin API route, instead of running the import code by hand.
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
