using SanctionScreen.Matching;
using Xunit;

namespace SanctionScreen.Matching.Tests;

public class PhoneticKeyGeneratorTests
{
    [Fact]
    public void EmptyInput_ReturnsEmptyKey()
    {
        Assert.Equal(string.Empty, PhoneticKeyGenerator.GenerateKey(""));
    }

    [Fact]
    public void KeepsFirstLetterAsIs()
    {
        string key = PhoneticKeyGenerator.GenerateKey("khalid");
        Assert.StartsWith("K", key);
    }

    [Theory]
    [InlineData("khaled", "khalid")]
    [InlineData("hussein", "husain")]
    public void SimilarSoundingNames_ShareTheSameKey(string a, string b)
    {
        Assert.Equal(PhoneticKeyGenerator.GenerateKey(a), PhoneticKeyGenerator.GenerateKey(b));
    }

    [Fact]
    public void FirstLetterIsKeptLiterally_ClassicSoundexLimitation()
    {
        // Like classic Soundex, the anchor letter is kept as-is rather than
        // merged into a consonant class, so a q/k spelling difference AT
        // THE START of a word is not bucketed together (this is a known,
        // accepted trade-off — see docs/DECISIONS.md — because the
        // phonetic key is only ever a candidate-lookup prefilter, never the
        // final score).
        Assert.NotEqual(PhoneticKeyGenerator.GenerateKey("qasim"), PhoneticKeyGenerator.GenerateKey("kasim"));
    }

    [Fact]
    public void ClearlyDifferentNames_DoNotShareAKey()
    {
        Assert.NotEqual(PhoneticKeyGenerator.GenerateKey("qahtani"), PhoneticKeyGenerator.GenerateKey("mohamed"));
    }

    [Fact]
    public void MergesQKGCluster()
    {
        // q/k/g should merge into the same code once past the first letter.
        Assert.Equal(PhoneticKeyGenerator.GenerateKey("yaqub"), PhoneticKeyGenerator.GenerateKey("yakub"));
    }
}
