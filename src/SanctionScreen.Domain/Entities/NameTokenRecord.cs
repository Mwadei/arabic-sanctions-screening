namespace SanctionScreen.Domain.Entities;

/// <summary>
/// Maps to the <c>NameToken</c> table: one normalized name token belonging to
/// an entity's primary name or one of its aliases, plus the phonetic key used
/// for fast candidate lookup (see <c>usp_GetCandidatesByPhoneticKeys</c>).
/// Named "<c>...Record</c>" rather than plain <c>NameToken</c> — which is the
/// table's actual name, per the brief — purely to avoid colliding in code
/// with <see cref="SanctionScreen.Matching.NameToken"/>, the in-memory token
/// type the matching engine already defines; <c>SanctionScreen.Infrastructure</c>
/// uses both types side by side when building these rows, so a distinct name
/// here avoids constant namespace-qualification noise. See
/// <c>docs/DECISIONS.md</c>.
/// </summary>
public sealed class NameTokenRecord
{
    public long Id { get; set; }

    public long EntityId { get; set; }

    /// <summary>
    /// The <c>EntityAlias</c> this token came from, or <c>null</c> if it came
    /// from the entity's <see cref="SanctionedEntity.PrimaryName"/> instead.
    /// </summary>
    public long? SourceAliasId { get; set; }

    /// <summary>The token's normalized (primary) spelling.</summary>
    public string TokenText { get; set; } = string.Empty;

    /// <summary>
    /// Soundex/Metaphone-style key from <see cref="SanctionScreen.Matching.PhoneticKeyGenerator"/>,
    /// indexed for fast candidate lookup. Never used as the final match score.
    /// </summary>
    public string PhoneticKey { get; set; } = string.Empty;

    /// <summary>Position of this token within its source name, 0-based.</summary>
    public int TokenOrder { get; set; }

    public bool IsConnector { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
