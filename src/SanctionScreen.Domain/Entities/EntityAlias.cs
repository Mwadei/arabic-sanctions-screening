namespace SanctionScreen.Domain.Entities;

/// <summary>Maps to the <c>EntityAlias</c> table: one alternate name for an entity.</summary>
public sealed class EntityAlias
{
    public long Id { get; set; }

    public long EntityId { get; set; }

    public string AliasName { get; set; } = string.Empty;

    /// <summary>
    /// Free-text alias classification carried over from the source list
    /// where it has one (OFAC's <c>alt_type</c>: "aka", "f.k.a.", "n.k.a.", ...).
    /// Defaults to "aka" for sources that don't distinguish alias types.
    /// </summary>
    public string AliasType { get; set; } = "aka";

    public DateTime CreatedAtUtc { get; set; }
}
