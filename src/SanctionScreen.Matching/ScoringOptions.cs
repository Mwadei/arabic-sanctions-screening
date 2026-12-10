namespace SanctionScreen.Matching;

/// <summary>
/// Tunable parameters for <see cref="Scorer"/>. <see cref="CommonGivenNames"/>/
/// weights could eventually be replaced with real corpus-derived word
/// frequencies once a larger imported list exists to compute them from; for
/// now these are a reasonable static default, documented here rather than
/// hidden inside the scoring code.
/// </summary>
public sealed class ScoringOptions
{
    /// <summary>Score at or above which <see cref="MatchResult.IsMatch"/> is true. Default 0.85.</summary>
    public double MatchThreshold { get; init; } = 0.85;

    /// <summary>Weight given to a token recognized as a common given name (e.g. "mohammed").</summary>
    public double CommonGivenNameWeight { get; init; } = 0.6;

    /// <summary>Weight given to a connector word (bin/ibn/bint/abu/ben).</summary>
    public double ConnectorWeight { get; init; } = 0.25;

    /// <summary>Weight given to any other token (treated as surname-like — the default, and the highest weight).</summary>
    public double DefaultWeight { get; init; } = 1.0;

    /// <summary>
    /// Fraction of a token's weight deducted when it appears in the input
    /// name but matches nothing in the candidate name — a stronger penalty,
    /// since an input detail the candidate record cannot account for is the
    /// more suspicious direction of mismatch for screening purposes.
    /// </summary>
    public double UnmatchedInputPenalty { get; init; } = 1.0;

    /// <summary>
    /// Fraction of a token's weight deducted when it appears in the
    /// candidate name but not the input — a lighter penalty, since a
    /// candidate record simply having more detail than the input provided
    /// (e.g. a middle name) is common and only mildly reduces confidence.
    /// </summary>
    public double UnmatchedCandidatePenalty { get; init; } = 0.15;

    /// <summary>
    /// Optional small flat boost applied to the final score when the
    /// caller supplies a secondary match signal (date of birth, nationality,
    /// ...). Not used unless the caller passes a boost value into
    /// <see cref="Scorer.Score"/>; default amount per signal is 0.03.
    /// </summary>
    public double SecondarySignalBoost { get; init; } = 0.03;

    /// <summary>
    /// Built-in default list of common Arabic given names (in their
    /// normalized Latin form) that carry less discriminative weight than a
    /// surname. This is a static placeholder for the real corpus-frequency
    /// weighting that could replace it once a real name list exists to
    /// compute frequencies from — see docs/DECISIONS.md.
    /// </summary>
    public static readonly IReadOnlyCollection<string> CommonGivenNames = new HashSet<string>(StringComparer.Ordinal)
    {
        // Each entry is the already-normalized (LatinNormalizer.BasicClean)
        // canonical form, not the raw display spelling — e.g. "Mohammed"
        // and "Saeed" normalize to "mohamed" and "said" respectively before
        // this set is ever consulted.
        "mohamed", "muhamad", "mohamad",
        "ahmed", "ahmad",
        "ali", "hasan",
        "husein", "husain", "hosein",
        "ibrahim", "ebrahim",
        "yusef", "yusuf", "yusif",
        "khaled", "khalid",
        "omar", "umar",
        "said", "sayed",
        "fatima", "fatma", "fatimah",
        "aisha", "aysha",
        "khadija",
        "mariam", "maryam",
        "amal",
        "hoda", "huda",
    };
}
