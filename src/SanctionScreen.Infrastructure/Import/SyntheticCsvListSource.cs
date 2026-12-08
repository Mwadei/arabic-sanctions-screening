using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using SanctionScreen.Domain.Entities;

namespace SanctionScreen.Infrastructure.Import;

/// <summary>
/// Reads <c>data/sample/synthetic-list.csv</c>: a small, entirely fictional
/// sanctions list purpose-built so the whole project (tests, the demo page,
/// this importer) can run with zero internet access, unlike the real OFAC
/// SDN list. See docs/DECISIONS.md for the column layout.
/// </summary>
public sealed class SyntheticCsvListSource : IListSource
{
    private readonly string _csvFilePath;

    public SyntheticCsvListSource(string csvFilePath)
    {
        _csvFilePath = csvFilePath;
    }

    public string SourceListName => "SYNTHETIC";

    public async Task<IReadOnlyList<ParsedEntity>> ReadAsync(CancellationToken cancellationToken = default)
    {
        var config = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
        };

        using var reader = new StreamReader(_csvFilePath);
        using var csv = new CsvReader(reader, config);

        var results = new List<ParsedEntity>();
        await foreach (var row in csv.GetRecordsAsync<SyntheticRow>(cancellationToken))
        {
            results.Add(ToParsedEntity(row));
        }

        return results;
    }

    private static ParsedEntity ToParsedEntity(SyntheticRow row)
    {
        var aliasNames = SplitList(row.Aliases);
        var aliasTypes = SplitList(row.AliasTypes);

        var aliases = new List<ParsedAlias>(aliasNames.Count);
        for (int i = 0; i < aliasNames.Count; i++)
        {
            string aliasType = i < aliasTypes.Count && aliasTypes[i].Length > 0 ? aliasTypes[i] : "aka";
            aliases.Add(new ParsedAlias(aliasNames[i], aliasType));
        }

        var attributes = new List<ParsedAttribute>();
        if (row.DateOfBirth is not null || !string.IsNullOrWhiteSpace(row.Nationality) || !string.IsNullOrWhiteSpace(row.PlaceOfBirth))
        {
            attributes.Add(new ParsedAttribute(row.DateOfBirth, EmptyToNull(row.Nationality), EmptyToNull(row.PlaceOfBirth)));
        }

        return new ParsedEntity(
            SourceId: row.SourceId,
            EntityType: ParseEntityType(row.EntityType),
            PrimaryName: row.PrimaryName,
            Programs: EmptyToNull(row.Programs),
            Remarks: EmptyToNull(row.Remarks),
            ListedDate: row.ListedDate,
            UpdatedDate: row.UpdatedDate,
            Aliases: aliases,
            Attributes: attributes);
    }

    private static EntityKind ParseEntityType(string value) => value.Trim().ToLowerInvariant() switch
    {
        "person" => EntityKind.Person,
        "company" => EntityKind.Company,
        "vessel" => EntityKind.Vessel,
        "aircraft" => EntityKind.Aircraft,
        _ => EntityKind.Unknown,
    };

    private static List<string> SplitList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return new List<string>();
        }

        return value.Split(';', StringSplitOptions.TrimEntries)
            .Where(part => part.Length > 0)
            .ToList();
    }

    private static string? EmptyToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>Raw CSV row shape, mapped by header name.</summary>
    private sealed class SyntheticRow
    {
        public string SourceId { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;
        public string PrimaryName { get; set; } = string.Empty;

        /// <summary>Semicolon-separated alternate spellings/names.</summary>
        public string? Aliases { get; set; }

        /// <summary>Semicolon-separated alias types, aligned by position with <see cref="Aliases"/>; defaults to "aka" per entry when blank.</summary>
        public string? AliasTypes { get; set; }

        /// <summary>Semicolon-separated program tags.</summary>
        public string? Programs { get; set; }

        public string? Remarks { get; set; }
        public DateOnly? ListedDate { get; set; }
        public DateOnly? UpdatedDate { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        public string? Nationality { get; set; }
        public string? PlaceOfBirth { get; set; }
    }
}
