namespace SanctionScreen.Matching;

/// <summary>
/// Pure data for <see cref="ArabicTransliterator"/>, kept in one file so the
/// transliteration rules are easy to review and extend without touching any
/// algorithm code.
///
/// Real-world Arabic-to-Latin name transliteration is driven far more by
/// convention and dialect than by a fixed letter-for-letter substitution
/// table — this is exactly why organizations that screen names (OFAC's own
/// SDN list included) maintain curated "also known as" alias lists instead
/// of relying purely on algorithmic transliteration. This table reflects
/// that reality with two layers:
///
///  1. <see cref="CommonWords"/> — a curated lexicon of the most frequently
///     seen Arabic given names, family-name elements, and compounds, each
///     mapped to the handful of Latin spellings they actually appear under
///     in real documents. This is where the accuracy for common names comes
///     from.
///  2. <see cref="LetterOptions"/> — a generic letter-by-letter fallback
///     used for any word not in the curated lexicon, so the engine still
///     produces a reasonable transliteration for uncommon names instead of
///     failing outright. See docs/DECISIONS.md for the documented limits of
///     this fallback (it cannot recover unwritten short vowels).
/// </summary>
public static class TransliterationTable
{
    /// <summary>
    /// Curated whole-word lexicon. Keys must already be normalized through
    /// <see cref="ArabicNormalizer"/> (no diacritics, unified letters).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> CommonWords = new Dictionary<string, string[]>
    {
        // Given names
        ["محمد"] = new[] { "muhammad", "mohammed", "mohamed", "mohamad" },
        ["احمد"] = new[] { "ahmed", "ahmad" },
        ["علي"] = new[] { "ali", "aly" },
        ["حسن"] = new[] { "hassan", "hasan" },
        ["حسين"] = new[] { "hussein", "husain", "hossein", "husein" },
        ["ابراهيم"] = new[] { "ibrahim", "ebrahim" },
        ["يوسف"] = new[] { "yousef", "yusuf", "youssef", "yousif" },
        ["خالد"] = new[] { "khaled", "khalid" },
        ["عمر"] = new[] { "omar", "umar" },
        ["سعيد"] = new[] { "saeed", "said", "sayed" },
        ["سعود"] = new[] { "saud", "saood" },
        ["فيصل"] = new[] { "faisal", "faysal" },
        ["سلطان"] = new[] { "sultan" },
        ["ناصر"] = new[] { "nasser", "nasir" },
        ["طارق"] = new[] { "tariq", "tarek" },
        ["كريم"] = new[] { "karim", "kareem" },
        ["رشيد"] = new[] { "rashid", "rasheed" },
        ["جميل"] = new[] { "jamil", "jameel" },
        ["وليد"] = new[] { "waleed", "walid" },
        ["زياد"] = new[] { "ziad", "zayed" },
        ["ماجد"] = new[] { "majed", "majid" },

        // Female given names
        ["فاطمه"] = new[] { "fatima", "fatma", "fatimah" }, // ة already unified to ه by ArabicNormalizer
        ["عائشه"] = new[] { "aisha", "aysha", "ayesha" },
        ["خديجه"] = new[] { "khadija", "khadijah" },
        ["مريم"] = new[] { "mariam", "maryam" },
        ["نوره"] = new[] { "noura", "nora", "noorah" },
        ["ساره"] = new[] { "sara", "sarah" },
        ["امل"] = new[] { "amal" },
        ["هدى"] = new[] { "hoda", "huda" },

        // "Abd-" compounds (the leading "عبد" is already glued onto the
        // following word by ArabicNormalizer before this lookup happens).
        ["عبدالله"] = new[] { "abdullah", "abdallah" },
        ["عبدالرحمن"] = new[] { "abdulrahman", "abdalrahman", "abdelrahman", "abdurrahman" },
        ["عبدالعزيز"] = new[] { "abdulaziz", "abdalaziz", "abdelaziz" },
        ["عبدالكريم"] = new[] { "abdulkarim", "abdalkarim", "abdelkarim" },
        ["عبدالملك"] = new[] { "abdulmalik", "abdalmalik" },
        ["عبدالوهاب"] = new[] { "abdulwahab", "abdelwahab" },
        ["عبدالهادي"] = new[] { "abdulhadi", "abdelhadi" },
        ["عبدالمجيد"] = new[] { "abdulmajeed", "abdelmajid" },
        ["عبدالقادر"] = new[] { "abdulqader", "abdelkader", "abdalqadir" },
        ["عبدالحميد"] = new[] { "abdulhamid", "abdelhamid" },

        // Family names / tribal names (commonly seen as surnames in Gulf
        // records — included because surnames carry the most scoring
        // weight in this engine).
        ["القحطاني"] = new[] { "al-qahtani", "alqahtani", "el-qahtani", "elqahtani" },
        ["الحربي"] = new[] { "al-harbi", "alharbi", "el-harbi" },
        ["الغامدي"] = new[] { "al-ghamdi", "alghamdi" },
        ["الدوسري"] = new[] { "al-dosari", "aldosari", "al-dossari" },
        ["العتيبي"] = new[] { "al-otaibi", "alotaibi", "al-otaybi" },
        ["المطيري"] = new[] { "al-mutairi", "almutairi" },
        ["الزهراني"] = new[] { "al-zahrani", "alzahrani" },
        ["الشهري"] = new[] { "al-shahri", "alshahri" },
        ["الشمري"] = new[] { "al-shammari", "alshammari" },
        ["العمري"] = new[] { "al-amri", "alamri", "al-omari" },

        // Connector words (kept here too so they transliterate
        // consistently; LatinNormalizer treats their Latin forms as
        // low-weight connectors regardless of which spelling is produced).
        ["بن"] = new[] { "bin", "ben" },
        ["ابن"] = new[] { "ibn" },
        ["بنت"] = new[] { "bint" },
        ["ابو"] = new[] { "abu" },
    };

    /// <summary>
    /// Generic per-letter fallback for words not found in
    /// <see cref="CommonWords"/>. The first entry in each array is the
    /// primary (most common) option; later entries are alternates used to
    /// build a small number of extra candidate spellings for the letters
    /// that are genuinely ambiguous in everyday transliteration.
    /// </summary>
    public static readonly IReadOnlyDictionary<char, string[]> LetterOptions = new Dictionary<char, string[]>
    {
        ['ا'] = new[] { "a" },
        ['ب'] = new[] { "b" },
        ['ت'] = new[] { "t" },
        ['ث'] = new[] { "th", "s", "t" },
        ['ج'] = new[] { "j", "g" },
        ['ح'] = new[] { "h" },
        ['خ'] = new[] { "kh", "k" },
        ['د'] = new[] { "d" },
        ['ذ'] = new[] { "dh", "z", "d" },
        ['ر'] = new[] { "r" },
        ['ز'] = new[] { "z" },
        ['س'] = new[] { "s" },
        ['ش'] = new[] { "sh" },
        ['ص'] = new[] { "s" },
        ['ض'] = new[] { "d" },
        ['ط'] = new[] { "t" },
        ['ظ'] = new[] { "z", "dh" },
        ['ع'] = new[] { "a", "" },
        ['غ'] = new[] { "gh", "g" },
        ['ف'] = new[] { "f" },
        ['ق'] = new[] { "q", "k", "g" },
        ['ك'] = new[] { "k" },
        ['ل'] = new[] { "l" },
        ['م'] = new[] { "m" },
        ['ن'] = new[] { "n" },
        ['ه'] = new[] { "h" },
        ['و'] = new[] { "w", "o", "u" },
        ['ي'] = new[] { "y", "i" },
        ['ء'] = new[] { "" },
    };

    /// <summary>
    /// Letters whose Latin rendering is genuinely ambiguous enough in
    /// everyday use that it is worth generating an alternate full-word
    /// candidate rather than only ever using the primary option.
    /// </summary>
    public static readonly IReadOnlyCollection<char> AmbiguousLetters = new[]
    {
        'ق', 'ث', 'ذ', 'خ', 'غ', 'ع', 'ظ',
    };
}
