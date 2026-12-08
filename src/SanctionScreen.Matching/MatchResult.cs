namespace SanctionScreen.Matching;

/// <summary>
/// One line of a match explanation: which input token matched which
/// candidate token, how similar they were judged to be, and which rule
/// produced that judgment. Mirrors the shape documented in docs/PLAN.md.
/// </summary>
/// <param name="Input">The input token's display spelling (the spelling that produced the best score).</param>
/// <param name="Candidate">The candidate token's display spelling (the spelling that produced the best score).</param>
/// <param name="Similarity">Jaro-Winkler similarity between the two spellings, in [0, 1].</param>
/// <param name="Rule">Which rule explains the match (e.g. "arabic transliteration", "abd-prefix canonicalization", "definite article handling", "fuzzy match (jaro-winkler)", "unmatched").</param>
public sealed record MatchExplanationEntry(string Input, string Candidate, double Similarity, string Rule);

/// <summary>Final output of the matching pipeline for one (input name, candidate name) pair.</summary>
/// <param name="InputName">The raw input name as supplied by the caller.</param>
/// <param name="MatchedName">The raw candidate name as supplied by the caller.</param>
/// <param name="Score">The weighted overall similarity score, in [0, 1].</param>
/// <param name="IsMatch">True when <see cref="Score"/> is at or above the configured threshold.</param>
/// <param name="Explanation">Per-token breakdown of how the score was reached, in input-token order, including unmatched tokens.</param>
public sealed record MatchResult(
    string InputName,
    string MatchedName,
    double Score,
    bool IsMatch,
    IReadOnlyList<MatchExplanationEntry> Explanation);
