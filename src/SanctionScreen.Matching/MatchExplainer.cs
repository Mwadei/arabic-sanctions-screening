namespace SanctionScreen.Matching;

/// <summary>
/// Turns an <see cref="AlignmentResult"/> into the structured, human-readable
/// explanation returned on <see cref="MatchResult.Explanation"/>: one entry
/// per matched token pair, plus one entry for every token that could not be
/// matched on either side, so the full picture of how a score was reached
/// is always visible — never just the final number.
/// </summary>
public static class MatchExplainer
{
    public static IReadOnlyList<MatchExplanationEntry> Explain(AlignmentResult alignment)
    {
        var entries = new List<MatchExplanationEntry>();

        foreach (TokenMatch match in alignment.Matches)
        {
            entries.Add(new MatchExplanationEntry(
                match.InputSpelling,
                match.CandidateSpelling,
                Math.Round(match.Similarity, 2),
                match.Rule));
        }

        foreach (NameToken unmatched in alignment.UnmatchedInputTokens)
        {
            entries.Add(new MatchExplanationEntry(unmatched.Primary, string.Empty, 0.0, "unmatched (input only)"));
        }

        foreach (NameToken unmatched in alignment.UnmatchedCandidateTokens)
        {
            entries.Add(new MatchExplanationEntry(string.Empty, unmatched.Primary, 0.0, "unmatched (candidate only)"));
        }

        return entries;
    }
}
