namespace SanctionScreen.Domain.Entities;

/// <summary>
/// Maps to the <c>EntityAttribute</c> table: optional biographical detail for
/// a person-type entity (date of birth, nationality, place of birth). Modeled
/// as one-to-many because source lists sometimes report more than one value
/// for the same entity (OFAC often lists an alternate DOB or nationality) —
/// every field is individually nullable since most are unknown most of the
/// time, and a row can carry just one of the three if that's all a source
/// reported.
/// </summary>
public sealed class EntityAttribute
{
    public long Id { get; set; }

    public long EntityId { get; set; }

    public DateOnly? DateOfBirth { get; set; }

    public string? Nationality { get; set; }

    public string? PlaceOfBirth { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
