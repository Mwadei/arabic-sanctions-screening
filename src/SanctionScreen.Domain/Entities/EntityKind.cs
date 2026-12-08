namespace SanctionScreen.Domain.Entities;

/// <summary>
/// The kind of thing a sanctions-list record identifies. Matches the
/// <c>SanctionedEntity.EntityType</c> column (stored as text so the database
/// stays self-describing without an application-side lookup table).
/// </summary>
public enum EntityKind
{
    Person,
    Company,
    Vessel,
    Aircraft,

    /// <summary>
    /// The source list did not say (OFAC's flat SDN.CSV leaves this blank for
    /// most non-individual records rather than always writing "entity").
    /// </summary>
    Unknown,
}
