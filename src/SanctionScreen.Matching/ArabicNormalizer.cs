using System.Text;

namespace SanctionScreen.Matching;

/// <summary>
/// First stage of the matching pipeline for Arabic-script input: strips
/// diacritics and tatweel, unifies the several written forms of alef and
/// other letters that are routinely written inconsistently, converts
/// Arabic-Indic digits to Latin digits, collapses whitespace, and joins a
/// split "Abd " + following word into one word so "عبدالرحمن" and
/// "عبد الرحمن" normalize identically.
///
/// This stage never transliterates to Latin script — it only cleans up
/// Arabic text so that <see cref="ArabicTransliterator"/> always sees a
/// single, consistent spelling of each word.
/// </summary>
public static class ArabicNormalizer
{
    // Diacritics (tashkeel) and other combining marks that carry no
    // information needed for name matching once removed: fatha, damma,
    // kasra, sukun, shadda, the tanwin forms, superscript alef, small high
    // marks used in some Qur'anic-style typesetting, and the Quranic hamza
    // placement marks that occasionally appear in names copied from
    // religious texts.
    private static readonly char[] DiacriticsToStrip =
    {
        'ً', // FATHATAN
        'ٌ', // DAMMATAN
        'ٍ', // KASRATAN
        'َ', // FATHA
        'ُ', // DAMMA
        'ِ', // KASRA
        'ّ', // SHADDA
        'ْ', // SUKUN
        'ٓ', // MADDAH ABOVE
        'ٔ', // HAMZA ABOVE
        'ٕ', // HAMZA BELOW
        'ٖ', // SUBSCRIPT ALEF
        'ٗ', // INVERTED DAMMA
        '٘', // MARK NOON GHUNNA
        'ٰ', // SUPERSCRIPT ALEF
        'ۖ', 'ۗ', 'ۘ', 'ۙ', 'ۚ',
        'ۛ', 'ۜ', '۟', '۠', 'ۡ',
        'ۢ', 'ۣ', 'ۤ', 'ۧ', 'ۨ',
        '۪', '۫', '۬', 'ۭ',
    };

    private const char Tatweel = 'ـ';

    // Letter unification map: several distinct Unicode code points that
    // Arabic writers use interchangeably (or inconsistently) for the same
    // sound in personal names.
    private static readonly Dictionary<char, char> LetterUnification = new()
    {
        ['أ'] = 'ا', // ALEF WITH HAMZA ABOVE
        ['إ'] = 'ا', // ALEF WITH HAMZA BELOW
        ['آ'] = 'ا', // ALEF WITH MADDA ABOVE
        ['ٱ'] = 'ا', // ALEF WASLA
        ['ٲ'] = 'ا', // ALEF WAVY HAMZA ABOVE (rare)
        ['ٳ'] = 'ا', // ALEF WAVY HAMZA BELOW (rare)
        ['ة'] = 'ه', // TAA MARBUTA -> HAA
        ['ى'] = 'ي', // ALEF MAKSURA -> YAA
        ['ؤ'] = 'و', // WAW WITH HAMZA ABOVE -> WAW
        ['ئ'] = 'ي', // YAA WITH HAMZA ABOVE -> YAA
    };

    // Arabic-Indic and Extended Arabic-Indic digits -> Latin digits.
    private static readonly Dictionary<char, char> DigitMap = new()
    {
        ['٠'] = '0', ['١'] = '1', ['٢'] = '2', ['٣'] = '3', ['٤'] = '4',
        ['٥'] = '5', ['٦'] = '6', ['٧'] = '7', ['٨'] = '8', ['٩'] = '9',
        ['۰'] = '0', ['۱'] = '1', ['۲'] = '2', ['۳'] = '3', ['۴'] = '4',
        ['۵'] = '5', ['۶'] = '6', ['۷'] = '7', ['۸'] = '8', ['۹'] = '9',
    };

    /// <summary>
    /// Normalizes a raw Arabic name string: strips diacritics/tatweel,
    /// unifies letter variants, converts digits, collapses whitespace, and
    /// joins a standalone "عبد" (Abd) token onto the word that follows it.
    /// </summary>
    public static string Normalize(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(input.Length);

        foreach (char c in input)
        {
            if (Array.IndexOf(DiacriticsToStrip, c) >= 0 || c == Tatweel)
            {
                continue;
            }

            if (DigitMap.TryGetValue(c, out char digit))
            {
                builder.Append(digit);
                continue;
            }

            if (LetterUnification.TryGetValue(c, out char unified))
            {
                builder.Append(unified);
                continue;
            }

            builder.Append(c);
        }

        string collapsed = CollapseWhitespace(builder.ToString());
        return JoinAbdPrefix(collapsed);
    }

    private static string CollapseWhitespace(string text)
    {
        var builder = new StringBuilder(text.Length);
        bool lastWasSpace = false;

        foreach (char c in text.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace)
                {
                    builder.Append(' ');
                    lastWasSpace = true;
                }
            }
            else
            {
                builder.Append(c);
                lastWasSpace = false;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// "عبد الرحمن" (Abd, space, al-Rahman) and "عبدالرحمن" (one word) refer
    /// to exactly the same name. This joins a standalone "عبد" token onto
    /// the word immediately following it so both spellings normalize to the
    /// same single word before transliteration.
    /// </summary>
    private static string JoinAbdPrefix(string text)
    {
        if (text.Length == 0)
        {
            return text;
        }

        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var result = new List<string>(words.Length);

        for (int i = 0; i < words.Length; i++)
        {
            if (words[i] == "عبد" && i + 1 < words.Length)
            {
                result.Add("عبد" + words[i + 1]);
                i++; // consume the next word too
            }
            else
            {
                result.Add(words[i]);
            }
        }

        return string.Join(' ', result);
    }
}
