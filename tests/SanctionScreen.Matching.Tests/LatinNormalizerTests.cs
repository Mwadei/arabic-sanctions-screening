using System.Linq;
using SanctionScreen.Matching;
using Xunit;

namespace SanctionScreen.Matching.Tests;

public class LatinNormalizerTests
{
    [Fact]
    public void LowercasesAndStripsPunctuation()
    {
        NormalizedName result = LatinNormalizer.Normalize("Saeed, Jr.");
        Assert.Equal(new[] { "said", "jr" }, Primaries(result));
    }

    [Fact]
    public void TreatsHyphenAndApostropheAsSeparators()
    {
        NormalizedName hyphenated = LatinNormalizer.Normalize("Al-Qahtani");
        NormalizedName spaced = LatinNormalizer.Normalize("Al Qahtani");

        Assert.Equal(Primaries(spaced), Primaries(hyphenated));
    }

    [Theory]
    [InlineData("Mahmoud", "mahmud")]
    [InlineData("Saleem", "salim")]
    [InlineData("Philip", "filip")]
    public void CollapsesDigraphs(string input, string expectedToken)
    {
        NormalizedName result = LatinNormalizer.Normalize(input);
        Assert.Equal(expectedToken, result.Tokens.Single().Primary);
    }

    [Theory]
    [InlineData("Hussein", "husein")]
    [InlineData("Youssef", "yusef")]
    public void CollapsesDoubledLetters(string input, string expectedToken)
    {
        NormalizedName result = LatinNormalizer.Normalize(input);
        Assert.Equal(expectedToken, result.Tokens.Single().Primary);
    }

    [Theory]
    [InlineData("Abdulrahman")]
    [InlineData("Abdel Rahman")]
    [InlineData("Abd al-Rahman")]
    [InlineData("Abd el-Rahman")]
    [InlineData("Abdurrahman")]
    public void AbdCompoundsCanonicalizeToTheSameSingleToken(string input)
    {
        NormalizedName result = LatinNormalizer.Normalize(input);
        Assert.Single(result.Tokens);
        Assert.Equal("abdrahman", result.Tokens[0].Primary);
        Assert.Equal("abd-prefix canonicalization", result.Tokens[0].Rule);
    }

    [Theory]
    [InlineData("Al-Qahtani")]
    [InlineData("Alqahtani")]
    [InlineData("El Qahtani")]
    [InlineData("ElQahtani")]
    public void DefiniteArticleVariantsCanonicalizeToTheSameSingleToken(string input)
    {
        NormalizedName result = LatinNormalizer.Normalize(input);
        Assert.Single(result.Tokens);
        Assert.Equal("alqahtani", result.Tokens[0].Primary);
        Assert.Equal("definite article handling", result.Tokens[0].Rule);
    }

    [Theory]
    [InlineData("bin")]
    [InlineData("ibn")]
    [InlineData("bint")]
    [InlineData("abu")]
    [InlineData("ben")]
    public void RecognizesConnectorWords(string connector)
    {
        NormalizedName result = LatinNormalizer.Normalize($"Mohammed {connector} Al-Qahtani");
        Assert.Equal(3, result.Tokens.Count);
        Assert.True(result.Tokens[1].IsConnector);
    }

    [Fact]
    public void ConnectorWordsAreNeverDropped()
    {
        NormalizedName result = LatinNormalizer.Normalize("Mohammed bin Saeed Al-Qahtani");
        Assert.Contains(result.Tokens, t => t.Primary == "bin" && t.IsConnector);
    }

    private static string[] Primaries(NormalizedName name) => name.Tokens.Select(t => t.Primary).ToArray();
}
