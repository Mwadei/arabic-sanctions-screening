namespace SanctionScreen.Domain.Entities;

/// <summary>
/// One row on one sanctions list: a person, company, vessel, or aircraft.
/// Maps directly to the <c>SanctionedEntity</c> table. <see cref="SourceList"/>
/// plus <see cref="SourceId"/> is the natural key back to the originating
/// list (e.g. "OFAC-SDN" + the OFAC <c>ent_num</c>, or "SYNTHETIC" + a made-up
/// id) — <see cref="Id"/> is a surrogate key local to this database.
/// </summary>
public sealed class SanctionedEntity
{
    public long Id { get; set; }

    /// <summary>Which list this record came from, e.g. "OFAC-SDN", "SYNTHETIC".</summary>
    public string SourceList { get; set; } = string.Empty;

    /// <summary>The record's identifier within its source list.</summary>
    public string SourceId { get; set; } = string.Empty;

    public EntityKind EntityType { get; set; } = EntityKind.Unknown;

    public string PrimaryName { get; set; } = string.Empty;

    /// <summary>Semicolon-separated sanctions program tags, e.g. "SDGT;CUBA".</summary>
    public string? Programs { get; set; }

    public string? Remarks { get; set; }

    public DateOnly? ListedDate { get; set; }

    public DateOnly? UpdatedDate { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
