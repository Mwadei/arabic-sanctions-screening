namespace SanctionScreen.Infrastructure.Import;

/// <summary>
/// Configuration for <see cref="OfacSdnListSource"/>. Bind this from
/// configuration (appsettings / environment variables), never hardcode a
/// download URL in code — see docs/DECISIONS.md for where these defaults
/// came from and how they were verified.
/// </summary>
public sealed class OfacImportOptions
{
    public const string SectionName = "OfacImport";

    /// <summary>
    /// The OFAC Sanctions List Service's flat CSV export of SDN primary
    /// records (one row per entity: id, name, type, programs, remarks, ...).
    /// </summary>
    public string SdnCsvUrl { get; set; } =
        "https://sanctionslistservice.ofac.treas.gov/api/download/sdn.csv";

    /// <summary>The matching export of SDN alternate names (aliases), keyed back to sdn.csv by ent_num.</summary>
    public string AltCsvUrl { get; set; } =
        "https://sanctionslistservice.ofac.treas.gov/api/download/alt.csv";

    /// <summary>
    /// The Sanctions List Service rejects requests with no User-Agent header
    /// (plain default HttpClient requests get refused) — this is sent as-is,
    /// so it can be overridden to identify a specific deployment/contact.
    /// </summary>
    public string UserAgent { get; set; } =
        "SanctionScreen/1.0 (+https://github.com/; portfolio project sanctions screening importer)";

    public int HttpTimeoutSeconds { get; set; } = 60;
}
