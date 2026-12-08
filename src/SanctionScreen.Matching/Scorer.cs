using System.Linq;

namespace SanctionScreen.Matching;

/// <summary>
/// Combines an <see cref="AlignmentResult"/> into a single weighted score.
///
/// Every matched token pair contributes <c>similarity * weight</c> to the
/// numerator, where rarer-sounding tokens (treated here as "anything not a
/// common given name" — see <see cref="ScoringOptions.CommonGivenNames"/>)
/// weigh more than common first names, and connector words (bin/ibn/bint/
/// abu/ben) weigh the least. The denominator is the total weight of the
/// input name's tokens, so a perfect match of every input token scores 1.0.
///
/// A token present in the input but matched to nothing is simply absent
/// from the numerator (a full loss of its weight by default — see
/// <see cref="ScoringOptions.UnmatchedInputPenalty"/>), which is a harsher
/// penalty than a token present only on the candidate side (e.g. a middle
/// name the input did not provide), which only incurs a small flat
/// deduction (<see cref="ScoringOptions.UnmatchedCandidatePenalty"/>) since
/// that is common and expected in real screening input.
/// </summary>
public static class Scorer
{
    public static MatchResult Score(
        string inputName,
        string candidateName,
        ScoringOptions? options = null,
        int secondarySignalMatches = 0)
    {
        options ??= new ScoringOptions();

        NormalizedName input = NormalizedNameBuilder.Build(inputName);
        NormalizedName candidate = NormalizedNameBuilder.Build(candidateName);

        AlignmentResult alignment = TokenAligner.Align(input, candidate);

        double numerator = 0.0;
        double denominator = 0.0;

        foreach (TokenMatch match in alignment.Matches)
        {
            double weight = TokenWeight(match.InputToken, options);
            numerator += match.Similarity * weight;
            denominator += weight;
        }

        foreach (NameToken unmatchedInput in alignment.UnmatchedInputTokens)
        {
            double weight = TokenWeight(unmatchedInput, options);
            denominator += weight;
            numerator += weight * (1.0 - options.UnmatchedInputPenalty);
        }

        foreach (NameToken unmatchedCandidate in alignment.UnmatchedCandidateTokens)
        {
            double weight = TokenWeight(unmatchedCandidate, options);
            numerator -= weight * options.UnmatchedCandidatePenalty;
        }

        double score;
        if (denominator <= 0.0)
        {
            score = 0.0;
        }
        else
        {
            score = (numerator / denominator) + (secondarySignalMatches * options.SecondarySignalBoost);
            score = Math.Clamp(score, 0.0, 1.0);
        }

        IReadOnlyList<MatchExplanationEntry> explanation = MatchExplainer.Explain(alignment);

        return new MatchResult(
            InputName: inputName,
            MatchedName: candidateName,
            Score: Math.Round(score, 4),
            IsMatch: score >= options.MatchThreshold,
            Explanation: explanation);
    }

    private static double TokenWeight(NameToken token, ScoringOptions options)
    {
        if (token.IsConnector)
        {
            return options.ConnectorWeight;
        }

        if (token.Spellings.Any(spelling => ScoringOptions.CommonGivenNames.Contains(spelling)))
        {
            return options.CommonGivenNameWeight;
        }

        return options.DefaultWeight;
    }
}
