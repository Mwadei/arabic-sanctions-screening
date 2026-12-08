using System.Linq;
using SanctionScreen.Matching;
using Xunit;

namespace SanctionScreen.Matching.Tests;

public class ArabicTransliteratorTests
{
    [Fact]
    public void CommonName_ProducesCuratedCandidates()
    {
        IReadOnlyList<string> candidates = ArabicTransliterator.Transliterate("محمد");

        Assert.Contains("muhamad", candidates); // muhammad -> doubled m collapses
        Assert.Contains("mohamed", candidates); // mohammed/mohamed both collapse here
        Assert.Contains("mohamad", candidates);
    }

    [Fact]
    public void AbdCompound_InCuratedLexicon_ProducesCanonicalForm()
    {
        IReadOnlyList<string> candidates = ArabicTransliterator.Transliterate("عبدالرحمن");

        Assert.Contains("abdrahman", candidates);
    }

    [Fact]
    public void AbdCompound_NotInCuratedLexicon_StillGetsAbdPrefix()
    {
        // "عبدالكريم" is in the curated lexicon, but a fabricated, clearly
        // fictional "abd-" compound that is NOT curated should still fall
        // back to the generic "abd" + transliterated-root path.
        IReadOnlyList<string> candidates = ArabicTransliterator.Transliterate("عبدفلان");

        Assert.Contains(candidates, c => c.StartsWith("abd", System.StringComparison.Ordinal));
    }

    [Fact]
    public void DefiniteArticleSurname_InCuratedLexicon_ProducesCanonicalForm()
    {
        IReadOnlyList<string> candidates = ArabicTransliterator.Transliterate("القحطاني");

        Assert.Contains("alqahtani", candidates);
    }

    [Fact]
    public void DefiniteArticlePrefix_NotInCuratedLexicon_StillGetsAlPrefix()
    {
        IReadOnlyList<string> candidates = ArabicTransliterator.Transliterate("الفلاني");

        Assert.Contains(candidates, c => c.StartsWith("al", System.StringComparison.Ordinal));
    }

    [Fact]
    public void UnknownWord_StillProducesAtLeastOneCandidate()
    {
        // A word with no curated entry and no abd/al prefix should still
        // produce something via the generic letter-fallback rather than an
        // empty result.
        IReadOnlyList<string> candidates = ArabicTransliterator.Transliterate("زنجبيل");

        Assert.NotEmpty(candidates);
    }

    [Fact]
    public void AmbiguousLetter_ProducesMoreThanOneCandidate()
    {
        // "ق" (qaf) is ambiguous (q/k/g); an uncurated word containing it
        // should produce an alternate spelling, not just one fixed option.
        IReadOnlyList<string> candidates = ArabicTransliterator.Transliterate("قرطبي");

        Assert.True(candidates.Count > 1, "Expected more than one candidate for a word with an ambiguous letter.");
    }

    [Fact]
    public void EmptyInput_ReturnsNoCandidates()
    {
        Assert.Empty(ArabicTransliterator.Transliterate(""));
    }
}
