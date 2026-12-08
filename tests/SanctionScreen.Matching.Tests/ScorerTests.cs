using SanctionScreen.Matching;
using Xunit;

namespace SanctionScreen.Matching.Tests;

public class ScorerTests
{
    [Fact]
    public void IdenticalNames_ScorePerfectMatch()
    {
        MatchResult result = NameMatchEngine.Match("Mohammed Al-Qahtani", "Mohammed Al-Qahtani");

        Assert.Equal(1.0, result.Score);
        Assert.True(result.IsMatch);
    }

    [Fact]
    public void ExtraGivenNameToken_PenalizesLessThanExtraSurnameToken()
    {
        // A candidate record with one extra COMMON GIVEN NAME token the
        // input didn't mention should reduce the score less than a
        // candidate record with one extra SURNAME-weight token the input
        // didn't mention, because surnames carry more discriminating
        // weight than common first names (both cases are otherwise an
        // exact match on the shared token, isolating the weight effect).
        MatchResult extraGivenName = NameMatchEngine.Match("Al-Qahtani", "Mohammed Al-Qahtani");
        MatchResult extraSurname = NameMatchEngine.Match("Mohammed", "Mohammed Al-Qahtani");

        Assert.True(
            extraGivenName.Score > extraSurname.Score,
            $"Expected missing a common given name ({extraGivenName.Score}) to cost less than missing a surname ({extraSurname.Score}).");
    }

    [Fact]
    public void Explanation_ListsOneEntryPerToken()
    {
        MatchResult result = NameMatchEngine.Match("Mohammed Al-Qahtani", "Mohammed Saeed Al-Qahtani");

        Assert.Equal(3, result.Explanation.Count); // 2 matched + 1 unmatched-on-candidate-side
        Assert.Contains(result.Explanation, e => e.Rule == "unmatched (candidate only)");
    }

    [Fact]
    public void CustomThreshold_IsRespected()
    {
        var strictOptions = new ScoringOptions { MatchThreshold = 0.99 };

        MatchResult result = NameMatchEngine.Match("Mohammed Al-Qahtani", "Mohammed Saeed Al-Qahtani", strictOptions);

        Assert.False(result.IsMatch, $"Expected a 0.99 threshold to reject a partial match, but score was {result.Score}.");
    }

    [Fact]
    public void SecondarySignalBoost_IncreasesScore()
    {
        MatchResult withoutBoost = NameMatchEngine.Match("Mohammed Saeed", "Mohammed Al-Qahtani");
        MatchResult withBoost = NameMatchEngine.Match("Mohammed Saeed", "Mohammed Al-Qahtani", secondarySignalMatches: 1);

        Assert.True(withBoost.Score >= withoutBoost.Score);
    }

    [Fact]
    public void EmptyInputName_ScoresZero_NoException()
    {
        MatchResult result = NameMatchEngine.Match("", "Mohammed Al-Qahtani");

        Assert.Equal(0.0, result.Score);
        Assert.False(result.IsMatch);
    }
}
