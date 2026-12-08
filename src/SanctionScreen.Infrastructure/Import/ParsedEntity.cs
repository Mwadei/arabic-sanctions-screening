using SanctionScreen.Domain.Entities;

namespace SanctionScreen.Infrastructure.Import;

/// <summary>One alias as parsed from a source list, before it has a database id.</summary>
public sealed record ParsedAlias(string AliasName, string AliasType);

/// <summary>One biographical attribute row as parsed from a source list.</summary>
public sealed record ParsedAttribute(DateOnly? DateOfBirth, string? Nationality, string? PlaceOfBirth);

/// <summary>
/// One sanctions-list record after parsing, before it has a database id.
/// This is the common shape every <see cref="IListSource"/> produces, so
/// <see cref="ListImporter"/> only has to know how to stage and merge one
/// shape regardless of which source list it came from.
/// </summary>
public sealed record ParsedEntity(
    string SourceId,
    EntityKind EntityType,
    string PrimaryName,
    string? Programs,
    string? Remarks,
    DateOnly? ListedDate,
    DateOnly? UpdatedDate,
    IReadOnlyList<ParsedAlias> Aliases,
    IReadOnlyList<ParsedAttribute> Attributes);
