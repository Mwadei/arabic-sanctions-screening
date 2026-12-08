namespace SanctionScreen.Matching;

/// <summary>
/// Single public entry point for the whole matching pipeline: normalization
/// (Arabic or Latin), transliteration, token alignment, scoring, and
/// explanation. This is the class application code (and, eventually,
/// <c>SanctionScreen.Application</c>) is expected to call — everything else
/// in this namespace is an internal stage it composes.
/// </summary>
public static class NameMatchEngine
{
    /// <summary>
    /// Screens <paramref name="inputName"/> against a single candidate name
    /// and returns the full scored, explained result. To screen against a
    /// list, call this once per candidate (see <see cref="PhoneticKeyGenerator"/>
    /// for how a real list would narrow the candidate pool first — not
    /// needed here, since this method already takes exactly one candidate).
    /// </summary>
    public static MatchResult Match(
        string inputName,
        string candidateName,
        ScoringOptions? options = null,
        int secondarySignalMatches = 0)
    {
        return Scorer.Score(inputName, candidateName, options, secondarySignalMatches);
    }
}
