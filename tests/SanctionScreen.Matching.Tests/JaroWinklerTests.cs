using SanctionScreen.Matching;
using Xunit;

namespace SanctionScreen.Matching.Tests;

public class JaroWinklerTests
{
    [Fact]
    public void IdenticalStrings_ScoreOne()
    {
        Assert.Equal(1.0, JaroWinkler.Similarity("qahtani", "qahtani"));
    }

    [Fact]
    public void EmptyStrings_ScoreOne()
    {
        Assert.Equal(1.0, JaroWinkler.Similarity("", ""));
    }

    [Fact]
    public void OneEmptyString_ScoresZero()
    {
        Assert.Equal(0.0, JaroWinkler.Similarity("", "qahtani"));
    }

    [Fact]
    public void CompletelyDifferentStrings_ScoreLow()
    {
        double similarity = JaroWinkler.Similarity("qahtani", "zzzzzzz");
        Assert.True(similarity < 0.5, $"Expected a low score, got {similarity}");
    }

    [Theory]
    [InlineData("mohamed", "muhamad")] // a/e and o/u vowel confusion
    [InlineData("khaled", "khalid")]   // e/i vowel confusion
    [InlineData("husein", "husain")]   // a/e vowel confusion
    [InlineData("husein", "hosein")]   // o/u vowel confusion
    public void VowelConfusionPairs_ScoreVeryHigh(string a, string b)
    {
        double similarity = JaroWinkler.Similarity(a, b);
        Assert.True(similarity >= 0.95, $"Expected a near-perfect score for '{a}' vs '{b}', got {similarity}");
    }

    [Fact]
    public void DoesNotTransitivelyEquateUnrelatedVowels()
    {
        // 'a' and 'i' are each separately confusable with 'e', but not with
        // each other directly — a direct a/i mismatch should NOT be treated
        // as a free match just because both pair with 'e'.
        double similarity = JaroWinkler.Similarity("salim", "salam");

        // They still share every other letter, so the score is reasonably
        // high, but not a perfect 1.0 the way true vowel-confusion pairs are.
        Assert.True(similarity < 1.0, $"Expected 'salim' vs 'salam' to fall short of a perfect score, got {similarity}");
    }

    [Fact]
    public void CommonPrefixBoostsScore()
    {
        // Same single-letter mismatch (one wrong, non-vowel-confusable
        // letter, six letters matching either way) placed at the end
        // (preserves the shared prefix) versus at the start (breaks it) —
        // isolates the Winkler prefix bonus from the base Jaro score.
        double mismatchAtEnd = JaroWinkler.Similarity("qahtani", "qahtanx");
        double mismatchAtStart = JaroWinkler.Similarity("xahtani", "qahtani");

        Assert.True(
            mismatchAtEnd > mismatchAtStart,
            $"Expected a shared prefix to score higher ({mismatchAtEnd}) than a shared suffix ({mismatchAtStart}).");
    }
}
