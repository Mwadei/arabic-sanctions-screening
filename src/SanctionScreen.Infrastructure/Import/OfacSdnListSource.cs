using System.Globalization;
using System.Text.RegularExpressions;
using CsvHelper;
using CsvHelper.Configuration;
using SanctionScreen.Domain.Entities;

namespace SanctionScreen.Infrastructure.Import;

/// <summary>
/// Reads the real OFAC Specially Designated Nationals (SDN) list from the US
/// Treasury's Sanctions List Service. Downloads <c>sdn.csv</c> (primary
/// records) and <c>alt.csv</c> (aliases, joined back to sdn.csv by
/// <c>ent_num</c>) and parses OFAC's flat, header-less CSV format — see
/// docs/DECISIONS.md for the exact column layout and why this format was
/// chosen over the XML/advanced-CSV alternatives OFAC also publishes.
///
/// Untested against the live feed from an automated test (the synthetic list
/// is what CI and the test suite depend on, by design — this needs internet
/// access that a CI runner or future developer's machine might not have),
/// but this class's column layout and parsing *was* verified by hand against
/// a real download of the live feed during development; see
/// docs/DECISIONS.md for exactly what was checked.
/// </summary>
public sealed class OfacSdnListSource : IListSource
{
    private const string NullPlaceholder = "-0-";

    // "DOB 10 Dec 1948" / "DOB 03 May 1938" — OFAC's remarks field is free
    // text, not structured data, so this (and the POB pattern below) is a
    // best-effort extraction, not a guarantee: an entity can have multiple
    // reported DOBs ("DOB 1965; alt. DOB 1966"), only the first is kept, and
    // an unusual remarks phrasing can simply not match. Nationality is not
    // extracted at all — OFAC's flat CSV format doesn't report it in any
    // reliably parseable way outside of this same free-text remarks field.
    private static readonly Regex DobPattern = new(
        @"DOB\s+(\d{1,2}\s+\w{3}\s+\d{4})", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex PobPattern = new(
        @"POB\s+([^;]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly HttpClient _httpClient;
    private readonly OfacImportOptions _options;

    public OfacSdnListSource(HttpClient httpClient, OfacImportOptions options)
    {
        _httpClient = httpClient;
        _options = options;
    }

    public string SourceListName => "OFAC-SDN";

    public async Task<IReadOnlyList<ParsedEntity>> ReadAsync(CancellationToken cancellationToken = default)
    {
        string sdnCsv = await DownloadAsync(_options.SdnCsvUrl, cancellationToken);
        string altCsv = await DownloadAsync(_options.AltCsvUrl, cancellationToken);

        var entities = ParseSdnCsv(sdnCsv);
        var aliasesByEntId = ParseAltCsv(altCsv);

        var results = new List<ParsedEntity>(entities.Count);
        foreach (var entity in entities)
        {
            var aliases = aliasesByEntId.TryGetValue(entity.EntNum, out var list)
                ? list
                : new List<ParsedAlias>();

            var attributes = new List<ParsedAttribute>();
            if (entity.EntityType == EntityKind.Person && !string.IsNullOrEmpty(entity.Remarks))
            {
                var (dob, pob) = ExtractDobAndPob(entity.Remarks);
                if (dob is not null || pob is not null)
                {
                    attributes.Add(new ParsedAttribute(dob, Nationality: null, pob));
                }
            }

            results.Add(new ParsedEntity(
                SourceId: entity.EntNum,
                EntityType: entity.EntityType,
                PrimaryName: entity.SdnName,
                Programs: entity.Program,
                Remarks: entity.Remarks,
                ListedDate: null,   // not present in the flat CSV export (see docs/DECISIONS.md)
                UpdatedDate: null,
                Aliases: aliases,
                Attributes: attributes));
        }

        return results;
    }

    private async Task<string> DownloadAsync(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd(_options.UserAgent);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private static List<SdnRow> ParseSdnCsv(string csvText)
    {
        var rows = new List<SdnRow>();
        using var stringReader = new StringReader(csvText);
        using var csv = new CsvReader(stringReader, HeaderlessConfig());

        while (csv.Read())
        {
            string entNum = csv.GetField(0) ?? string.Empty;
            string sdnName = csv.GetField(1) ?? string.Empty;
            string sdnType = NullIfPlaceholder(csv.GetField(2)) ?? string.Empty;
            string? program = NullIfPlaceholder(csv.GetField(3));
            string? remarks = NullIfPlaceholder(csv.GetField(11));

            rows.Add(new SdnRow(entNum, sdnName, MapEntityType(sdnType), program, remarks));
        }

        return rows;
    }

    private static Dictionary<string, List<ParsedAlias>> ParseAltCsv(string csvText)
    {
        var result = new Dictionary<string, List<ParsedAlias>>();
        using var stringReader = new StringReader(csvText);
        using var csv = new CsvReader(stringReader, HeaderlessConfig());

        while (csv.Read())
        {
            string entNum = csv.GetField(0) ?? string.Empty;
            string altType = NullIfPlaceholder(csv.GetField(2)) ?? "aka";
            string? altName = NullIfPlaceholder(csv.GetField(3));

            if (altName is null)
            {
                continue;
            }

            if (!result.TryGetValue(entNum, out var list))
            {
                list = new List<ParsedAlias>();
                result[entNum] = list;
            }

            list.Add(new ParsedAlias(altName, altType));
        }

        return result;
    }

    private static CsvConfiguration HeaderlessConfig() => new(CultureInfo.InvariantCulture)
    {
        HasHeaderRecord = false,
        BadDataFound = null,
        MissingFieldFound = null,
    };

    private static string? NullIfPlaceholder(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim() == NullPlaceholder)
        {
            return null;
        }

        return value.Trim();
    }

    private static EntityKind MapEntityType(string sdnType) => sdnType.ToLowerInvariant() switch
    {
        "individual" => EntityKind.Person,
        "vessel" => EntityKind.Vessel,
        "aircraft" => EntityKind.Aircraft,
        "" => EntityKind.Company, // OFAC leaves this blank for the great majority of non-individual (entity/company) records
        _ => EntityKind.Company,
    };

    private static (DateOnly? Dob, string? Pob) ExtractDobAndPob(string remarks)
    {
        DateOnly? dob = null;
        Match dobMatch = DobPattern.Match(remarks);
        if (dobMatch.Success && DateOnly.TryParseExact(
                dobMatch.Groups[1].Value, "d MMM yyyy", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateOnly parsed))
        {
            dob = parsed;
        }

        string? pob = null;
        Match pobMatch = PobPattern.Match(remarks);
        if (pobMatch.Success)
        {
            pob = pobMatch.Groups[1].Value.Trim();
        }

        return (dob, pob);
    }

    private sealed record SdnRow(string EntNum, string SdnName, EntityKind EntityType, string? Program, string? Remarks);
}
