namespace SanctionScreen.Matching;

/// <summary>
/// Small helper for recognizing Arabic-script text. Used to decide whether a
/// name (or a single token within a name) should go through
/// <see cref="ArabicNormalizer"/> and <see cref="ArabicTransliterator"/>, or
/// whether it is already Latin script and should go straight through
/// <see cref="LatinNormalizer"/>.
/// </summary>
public static class ArabicScript
{
    // Arabic, Arabic Supplement, and Arabic Presentation Forms-A/B blocks.
    // This comfortably covers the letters, hamza carriers, and diacritics
    // used in modern Arabic personal names.
    private const char ArabicBlockStart = '؀';
    private const char ArabicBlockEnd = 'ۿ';
    private const char ArabicSupplementStart = 'ݐ';
    private const char ArabicSupplementEnd = 'ݿ';
    private const char ArabicPresentationAStart = 'ﭐ';
    private const char ArabicPresentationAEnd = '﷿';
    private const char ArabicPresentationBStart = 'ﹰ';
    private const char ArabicPresentationBEnd = '﻿';

    /// <summary>True if the character falls in any Arabic Unicode block.</summary>
    public static bool IsArabicLetter(char c)
    {
        return (c >= ArabicBlockStart && c <= ArabicBlockEnd)
            || (c >= ArabicSupplementStart && c <= ArabicSupplementEnd)
            || (c >= ArabicPresentationAStart && c <= ArabicPresentationAEnd)
            || (c >= ArabicPresentationBStart && c <= ArabicPresentationBEnd);
    }

    /// <summary>
    /// True if the text contains at least one Arabic-script letter. A name
    /// is treated as "Arabic" for pipeline-routing purposes as soon as any
    /// Arabic letter appears in it.
    /// </summary>
    public static bool ContainsArabicText(string text)
    {
        foreach (char c in text)
        {
            if (IsArabicLetter(c))
            {
                return true;
            }
        }

        return false;
    }
}
