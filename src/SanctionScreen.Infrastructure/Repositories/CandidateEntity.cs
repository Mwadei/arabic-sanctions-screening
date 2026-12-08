namespace SanctionScreen.Infrastructure.Repositories;

/// <summary>
/// One row returned by <c>usp_GetCandidatesByPhoneticKeys</c>. A plain
/// mutable class with a parameterless constructor, not a positional record:
/// Dapper materializes rows either via a matching constructor or via
/// property setters, and the constructor-matching path failed to bridge
/// SQL Server's DATE columns (surfaced by ADO.NET as <see cref="DateTime"/>)
/// into this type's <see cref="DateOnly"/> properties — the property-setter
/// path Dapper uses for a plain settable class handles that conversion
/// without issue.
/// </summary>
public sealed class CandidateEntity
{
    public long Id { get; set; }
    public string SourceList { get; set; } = string.Empty;
    public string SourceId { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string PrimaryName { get; set; } = string.Empty;
    public string? Programs { get; set; }
    public string? Remarks { get; set; }
    public DateOnly? ListedDate { get; set; }
    public DateOnly? UpdatedDate { get; set; }
}
