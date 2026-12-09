using SanctionScreen.Application.Abstractions;
using SanctionScreen.Infrastructure.Import;

namespace SanctionScreen.Infrastructure.Postgres.Import;

/// <summary>
/// The PostgreSQL equivalent of
/// <c>SanctionScreen.Infrastructure.Import.ListImportService</c>: implements
/// <see cref="IListImportService"/> (the admin-only
/// <c>POST /api/v1/lists/refresh</c> route) by wrapping
/// <see cref="PostgresListImporter"/> and the SAME two <see cref="IListSource"/>s
/// the SQL Server path uses — <see cref="SyntheticCsvListSource"/> and
/// <see cref="OfacSdnListSource"/>, both reused directly from
/// <c>SanctionScreen.Infrastructure</c> rather than reimplemented, since
/// neither has any SQL-Server-specific coupling (see
/// <c>PostgresListImporter</c>'s doc comment and docs/DECISIONS.md).
/// </summary>
public sealed class PostgresListImportService : IListImportService
{
    private readonly string _connectionString;
    private readonly string _syntheticCsvPath;
    private readonly OfacImportOptions _ofacOptions;
    private readonly HttpClient _httpClient;

    public PostgresListImportService(string connectionString, string syntheticCsvPath, OfacImportOptions ofacOptions, HttpClient httpClient)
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

        var importer = new PostgresListImporter(_connectionString);
        ImportResult result = await importer.ImportAsync(listSource, cancellationToken);

        return new ImportSummary(result.ImportRunId, result.SourceList, result.EntityCount, result.AliasCount, result.TokenCount);
    }
}
