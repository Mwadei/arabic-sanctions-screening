using System.Linq;

namespace SanctionScreen.Matching;

/// <summary>One aligned pair of tokens, with the spellings that produced the best score.</summary>
public sealed record TokenMatch(
    NameToken InputToken,
    NameToken CandidateToken,
    string InputSpelling,
    string CandidateSpelling,
    double Similarity,
    string Rule);

/// <summary>
/// The result of aligning two names' tokens: the matched pairs, plus
/// whatever tokens on either side were left over (e.g. a middle name
/// present on only one side, or a name that genuinely has nothing in
/// common with the candidate).
/// </summary>
public sealed record AlignmentResult(
    IReadOnlyList<TokenMatch> Matches,
    IReadOnlyList<NameToken> UnmatchedInputTokens,
    IReadOnlyList<NameToken> UnmatchedCandidateTokens);

/// <summary>
/// Finds the best pairing between an input name's tokens and a candidate
/// name's tokens. Name order can vary ("Mohammed Al-Qahtani" vs
/// "Al-Qahtani Mohammed") and a token can be missing on either side (a
/// middle name present in one record but not the other) — this aligner
/// does not assume positional order at all. It instead scores every
/// possible (input token, candidate token) pair using the best-scoring
/// spelling combination for each, then greedily accepts matches from
/// highest similarity to lowest, skipping any token already claimed by a
/// higher-scoring pair. This greedy best-first strategy is a simple,
/// well-known approximation of optimal bipartite matching that is more
/// than sufficient for the small token counts (2-5) that real person and
/// company names have.
/// </summary>
public static class TokenAligner
{
    public static AlignmentResult Align(NormalizedName input, NormalizedName candidate)
    {
        IReadOnlyList<NameToken> inputTokens = input.Tokens;
        IReadOnlyList<NameToken> candidateTokens = candidate.Tokens;

        var candidatePairs = new List<(int InputIndex, int CandidateIndex, string InputSpelling, string CandidateSpelling, double Similarity)>();

        for (int i = 0; i < inputTokens.Count; i++)
        {
            for (int j = 0; j < candidateTokens.Count; j++)
            {
                (string bestInputSpelling, string bestCandidateSpelling, double bestSimilarity) =
                    BestSpellingMatch(inputTokens[i], candidateTokens[j]);

                candidatePairs.Add((i, j, bestInputSpelling, bestCandidateSpelling, bestSimilarity));
            }
        }

        candidatePairs.Sort((a, b) => b.Similarity.CompareTo(a.Similarity));

        var usedInput = new bool[inputTokens.Count];
        var usedCandidate = new bool[candidateTokens.Count];
        var matchesWithIndex = new List<(int InputIndex, TokenMatch Match)>();

        foreach (var pair in candidatePairs)
        {
            if (usedInput[pair.InputIndex] || usedCandidate[pair.CandidateIndex])
            {
                continue;
            }

            usedInput[pair.InputIndex] = true;
            usedCandidate[pair.CandidateIndex] = true;

            NameToken inputToken = inputTokens[pair.InputIndex];
            NameToken candidateToken = candidateTokens[pair.CandidateIndex];

            string rule = DetermineRule(inputToken, candidateToken, pair.InputSpelling, pair.CandidateSpelling, pair.Similarity);

            matchesWithIndex.Add((pair.InputIndex, new TokenMatch(
                inputToken,
                candidateToken,
                pair.InputSpelling,
                pair.CandidateSpelling,
                pair.Similarity,
                rule)));
        }

        // Keep matches in input-token order for a stable, readable explanation.
        matchesWithIndex.Sort((a, b) => a.InputIndex.CompareTo(b.InputIndex));
        var matches = matchesWithIndex.Select(m => m.Match).ToList();

        var unmatchedInput = new List<NameToken>();
        for (int i = 0; i < inputTokens.Count; i++)
        {
            if (!usedInput[i])
            {
                unmatchedInput.Add(inputTokens[i]);
            }
        }

        var unmatchedCandidate = new List<NameToken>();
        for (int j = 0; j < candidateTokens.Count; j++)
        {
            if (!usedCandidate[j])
            {
                unmatchedCandidate.Add(candidateTokens[j]);
            }
        }

        return new AlignmentResult(matches, unmatchedInput, unmatchedCandidate);
    }

    private static (string InputSpelling, string CandidateSpelling, double Similarity) BestSpellingMatch(
        NameToken inputToken,
        NameToken candidateToken)
    {
        string bestInput = inputToken.Primary;
        string bestCandidate = candidateToken.Primary;
        double best = -1.0;

        foreach (string inputSpelling in inputToken.Spellings)
        {
            foreach (string candidateSpelling in candidateToken.Spellings)
            {
                double similarity = JaroWinkler.Similarity(inputSpelling, candidateSpelling);
                if (similarity > best)
                {
                    best = similarity;
                    bestInput = inputSpelling;
                    bestCandidate = candidateSpelling;
                }
            }
        }

        return (bestInput, bestCandidate, best);
    }

    private static string DetermineRule(
        NameToken inputToken,
        NameToken candidateToken,
        string inputSpelling,
        string candidateSpelling,
        double similarity)
    {
        if (inputToken.IsConnector && candidateToken.IsConnector)
        {
            return "connector word";
        }

        bool exactSpellingMatch = string.Equals(inputSpelling, candidateSpelling, StringComparison.Ordinal);

        // Prefer whichever side's structural rule is the more specific one
        // (abd-prefix / definite-article beat a generic "latin
        // normalization" or "arabic transliteration" tag).
        string[] specificRules = { "abd-prefix canonicalization", "definite article handling" };

        if (specificRules.Contains(inputToken.Rule))
        {
            return inputToken.Rule;
        }

        if (specificRules.Contains(candidateToken.Rule))
        {
            return candidateToken.Rule;
        }

        if (exactSpellingMatch && (inputToken.Rule == "arabic transliteration" || candidateToken.Rule == "arabic transliteration"))
        {
            return "arabic transliteration";
        }

        if (exactSpellingMatch)
        {
            return "exact match";
        }

        return "fuzzy match (jaro-winkler)";
    }
}
