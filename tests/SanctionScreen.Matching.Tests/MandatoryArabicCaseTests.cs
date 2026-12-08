using SanctionScreen.Matching;
using Xunit;
using Xunit.Abstractions;

namespace SanctionScreen.Matching.Tests;

/// <summary>
/// The mandatory Arabic name-matching test cases from docs/PLAN.md. Every
/// row in that table has its own test here. All names used are synthetic/
/// fictional — chosen only because they are common Arabic given names,
/// compounds, and tribal surnames, never because they refer to any real
/// sanctioned individual or any real non-public data.
///
/// Phase 2 is not considered done until every test in this file passes.
/// </summary>
public class MandatoryArabicCaseTests
{
    private readonly ITestOutputHelper _output;

    public MandatoryArabicCaseTests(ITestOutputHelper output)
    {
        _output = output;
    }

    // ------------------------------------------------------------------
    // Row: Common first names — Mohammed / Muhammad / Mohamed / Mohamad / محمد
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("Mohammed", "Muhammad")]
    [InlineData("Mohammed", "Mohamed")]
    [InlineData("Mohammed", "Mohamad")]
    [InlineData("Muhammad", "Mohamad")]
    [InlineData("Muhammad", "Mohamed")]
    [InlineData("Mohamed", "Mohamad")]
    [InlineData("محمد", "Mohammed")]
    [InlineData("محمد", "Muhammad")]
    [InlineData("محمد", "Mohamed")]
    [InlineData("محمد", "Mohamad")]
    public void CommonFirstNameVariants_Match(string a, string b)
    {
        AssertMatches(a, b);
    }

    // ------------------------------------------------------------------
    // Row: Abd- compounds — Abdulrahman / Abd al-Rahman / Abdel Rahman /
    // Abdurrahman / عبدالرحمن / عبد الرحمن
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("Abdulrahman", "Abd al-Rahman")]
    [InlineData("Abdulrahman", "Abdel Rahman")]
    [InlineData("Abdulrahman", "Abdurrahman")]
    [InlineData("Abd al-Rahman", "Abdel Rahman")]
    [InlineData("Abd al-Rahman", "Abdurrahman")]
    [InlineData("Abdel Rahman", "Abdurrahman")]
    [InlineData("عبدالرحمن", "Abdulrahman")]
    [InlineData("عبدالرحمن", "Abd al-Rahman")]
    [InlineData("عبدالرحمن", "Abdel Rahman")]
    [InlineData("عبدالرحمن", "Abdurrahman")]
    [InlineData("عبد الرحمن", "عبدالرحمن")]
    [InlineData("عبد الرحمن", "Abdulrahman")]
    public void AbdCompoundVariants_Match(string a, string b)
    {
        AssertMatches(a, b);
    }

    // ------------------------------------------------------------------
    // Row: Definite article — Al-Qahtani / Alqahtani / El Qahtani / القحطاني
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("Al-Qahtani", "Alqahtani")]
    [InlineData("Al-Qahtani", "El Qahtani")]
    [InlineData("Alqahtani", "El Qahtani")]
    [InlineData("القحطاني", "Al-Qahtani")]
    [InlineData("القحطاني", "Alqahtani")]
    [InlineData("القحطاني", "El Qahtani")]
    public void DefiniteArticleVariants_Match(string a, string b)
    {
        AssertMatches(a, b);
    }

    // ------------------------------------------------------------------
    // Row: Vowel variation — Yousef / Yusuf / Youssef / Yousif / يوسف
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("Yousef", "Yusuf")]
    [InlineData("Yousef", "Youssef")]
    [InlineData("Yousef", "Yousif")]
    [InlineData("Yusuf", "Youssef")]
    [InlineData("Yusuf", "Yousif")]
    [InlineData("Youssef", "Yousif")]
    [InlineData("يوسف", "Yousef")]
    [InlineData("يوسف", "Yusuf")]
    [InlineData("يوسف", "Youssef")]
    [InlineData("يوسف", "Yousif")]
    public void VowelVariation_Match(string a, string b)
    {
        AssertMatches(a, b);
    }

    // ------------------------------------------------------------------
    // Row: Consonant variation — Khaled / Khalid / خالد
    //                        and Hussein / Husain / Hossein / حسين
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("Khaled", "Khalid")]
    [InlineData("خالد", "Khaled")]
    [InlineData("خالد", "Khalid")]
    public void ConsonantVariation_Khaled_Match(string a, string b)
    {
        AssertMatches(a, b);
    }

    [Theory]
    [InlineData("Hussein", "Husain")]
    [InlineData("Hussein", "Hossein")]
    [InlineData("Husain", "Hossein")]
    [InlineData("حسين", "Hussein")]
    [InlineData("حسين", "Husain")]
    [InlineData("حسين", "Hossein")]
    public void ConsonantVariation_Hussein_Match(string a, string b)
    {
        AssertMatches(a, b);
    }

    // ------------------------------------------------------------------
    // Row: Taa marbuta / hamza — فاطمة / فاطمه  and  أحمد / احمد / Ahmed / Ahmad
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("فاطمة", "فاطمه")]
    public void TaaMarbutaVariants_Match(string a, string b)
    {
        AssertMatches(a, b);
    }

    [Theory]
    [InlineData("أحمد", "احمد")]
    [InlineData("أحمد", "Ahmed")]
    [InlineData("أحمد", "Ahmad")]
    [InlineData("احمد", "Ahmed")]
    [InlineData("احمد", "Ahmad")]
    [InlineData("Ahmed", "Ahmad")]
    public void HamzaVariants_Match(string a, string b)
    {
        AssertMatches(a, b);
    }

    // ------------------------------------------------------------------
    // Row: Word order — "Al-Qahtani Mohammed" vs "Mohammed Al-Qahtani"
    // ------------------------------------------------------------------

    [Fact]
    public void WordOrder_DoesNotAffectMatch()
    {
        AssertMatches("Al-Qahtani Mohammed", "Mohammed Al-Qahtani");
    }

    // ------------------------------------------------------------------
    // Row: Missing middle name — "Mohammed Al-Qahtani" should match
    // "Mohammed Saeed Al-Qahtani", with a lower score than a full match.
    // ------------------------------------------------------------------

    [Fact]
    public void MissingMiddleName_StillMatches_WithLowerScore()
    {
        MatchResult fullMatch = NameMatchEngine.Match("Mohammed Al-Qahtani", "Mohammed Al-Qahtani");
        MatchResult partialMatch = NameMatchEngine.Match("Mohammed Al-Qahtani", "Mohammed Saeed Al-Qahtani");

        _output.WriteLine($"Full match score: {fullMatch.Score}");
        _output.WriteLine($"Partial match score: {partialMatch.Score}");
        LogExplanation(partialMatch);

        Assert.True(partialMatch.IsMatch, $"Expected a match. Score was {partialMatch.Score}.");
        Assert.True(
            partialMatch.Score < fullMatch.Score,
            $"Expected the missing-middle-name match ({partialMatch.Score}) to score lower than the full match ({fullMatch.Score}).");
    }

    // ------------------------------------------------------------------
    // Row: Must NOT match — clearly different names stay below threshold.
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("Khaled Al-Harbi", "Mohammed Al-Qahtani")]
    [InlineData("Ibrahim Al-Zahrani", "Saeed Al-Mutairi")]
    [InlineData("Fatima Al-Ghamdi", "Omar Al-Shammari")]
    public void ClearlyDifferentNames_DoNotMatch(string a, string b)
    {
        MatchResult result = NameMatchEngine.Match(a, b);
        LogExplanation(result);

        Assert.False(result.IsMatch, $"Expected '{a}' and '{b}' not to match, but scored {result.Score}.");
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private void AssertMatches(string a, string b)
    {
        MatchResult result = NameMatchEngine.Match(a, b);
        LogExplanation(result);

        Assert.True(result.IsMatch, $"Expected '{a}' and '{b}' to match, but scored {result.Score}.");
    }

    private void LogExplanation(MatchResult result)
    {
        _output.WriteLine($"'{result.InputName}' vs '{result.MatchedName}' => score {result.Score}, isMatch {result.IsMatch}");
        foreach (MatchExplanationEntry entry in result.Explanation)
        {
            _output.WriteLine($"    {entry.Input,-15} <-> {entry.Candidate,-15} sim={entry.Similarity:0.00} rule={entry.Rule}");
        }
    }
}
