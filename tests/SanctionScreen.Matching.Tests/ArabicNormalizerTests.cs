using SanctionScreen.Matching;
using Xunit;

namespace SanctionScreen.Matching.Tests;

public class ArabicNormalizerTests
{
    [Fact]
    public void StripsDiacritics()
    {
        // مُحَمَّد with full diacritics should normalize the same as the bare
        // consonant skeleton محمد.
        string withDiacritics = "مُحَمَّد";
        string plain = "محمد";

        Assert.Equal(ArabicNormalizer.Normalize(plain), ArabicNormalizer.Normalize(withDiacritics));
    }

    [Fact]
    public void StripsTatweel()
    {
        string withTatweel = "محـــمد"; // tatweel inserted between letters
        string plain = "محمد";

        Assert.Equal(ArabicNormalizer.Normalize(plain), ArabicNormalizer.Normalize(withTatweel));
    }

    [Theory]
    [InlineData("أحمد", "احمد")]
    [InlineData("إحمد", "احمد")]
    [InlineData("آحمد", "احمد")]
    public void UnifiesAlefForms(string variant, string expectedUnifiedBase)
    {
        Assert.Equal(ArabicNormalizer.Normalize(expectedUnifiedBase), ArabicNormalizer.Normalize(variant));
    }

    [Fact]
    public void UnifiesTaaMarbutaToHaa()
    {
        Assert.Equal(ArabicNormalizer.Normalize("فاطمه"), ArabicNormalizer.Normalize("فاطمة"));
    }

    [Fact]
    public void UnifiesAlefMaksuraToYaa()
    {
        Assert.Equal(ArabicNormalizer.Normalize("موسي"), ArabicNormalizer.Normalize("موسى"));
    }

    [Fact]
    public void ConvertsArabicIndicDigitsToLatinDigits()
    {
        Assert.Equal("1995", ArabicNormalizer.Normalize("١٩٩٥"));
    }

    [Fact]
    public void CollapsesWhitespace()
    {
        Assert.Equal("محمد القحطاني", ArabicNormalizer.Normalize("  محمد    القحطاني  "));
    }

    [Fact]
    public void JoinsSplitAbdPrefixWithFollowingWord()
    {
        Assert.Equal(ArabicNormalizer.Normalize("عبدالرحمن"), ArabicNormalizer.Normalize("عبد الرحمن"));
    }
}
