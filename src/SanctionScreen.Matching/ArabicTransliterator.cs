using System.Text;

namespace SanctionScreen.Matching;

/// <summary>
/// Turns a single normalized Arabic word (already processed by
/// <see cref="ArabicNormalizer"/>) into several plausible Latin-script
/// spellings. See <see cref="TransliterationTable"/> for the data this is
/// built on, and docs/DECISIONS.md for why a curated lexicon plus a generic
/// letter-fallback is used instead of a purely algorithmic approach.
/// </summary>
public static class ArabicTransliterator
{
    private const int MaxCandidatesPerWord = 6;

    /// <summary>
    /// Returns one or more candidate Latin spellings for a single
    /// normalized Arabic word. Candidates are already run through
    /// <see cref="LatinNormalizer"/>'s single-token cleanup so they compare
    /// cleanly against Latin-script input.
    /// </summary>
    public static IReadOnlyList<string> Transliterate(string normalizedArabicWord)
    {
        if (string.IsNullOrEmpty(normalizedArabicWord))
        {
            return Array.Empty<string>();
        }

        var candidates = TransliterateCore(normalizedArabicWord);

        var cleaned = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (string candidate in candidates)
        {
            if (string.IsNullOrEmpty(candidate))
            {
                continue;
            }

            string normalized = LatinNormalizer.NormalizeSingleToken(candidate);
            if (normalized.Length > 0 && seen.Add(normalized))
            {
                cleaned.Add(normalized);
            }

            if (cleaned.Count >= MaxCandidatesPerWord)
            {
                break;
            }
        }

        return cleaned;
    }

    private static IReadOnlyList<string> TransliterateCore(string word)
    {
        // 1. Curated whole-word lexicon — the highest-accuracy path.
        if (TransliterationTable.CommonWords.TryGetValue(word, out string[]? known))
        {
            return known;
        }

        // 2. "Abd" compounds not in the curated lexicon: transliterate the
        //    root after "عبد" (already glued on by ArabicNormalizer) and
        //    prefix every candidate with "abd".
        if (word.StartsWith("عبد", StringComparison.Ordinal) && word.Length > 3)
        {
            string root = word[3..];
            IReadOnlyList<string> rootCandidates = TransliterateCore(root);
            var prefixed = new List<string>();
            foreach (string r in rootCandidates)
            {
                prefixed.Add("abd" + r);
            }

            return prefixed.Count > 0 ? prefixed : new[] { "abd" + GenericLetterTransliteration(root, useAlternates: false) };
        }

        // 3. Definite-article prefix "ال" not in the curated lexicon:
        //    transliterate the root and offer both the glued ("al" + root)
        //    and hyphenated ("al-" + root) forms, matching how
        //    LatinNormalizer canonicalizes definite articles.
        if (word.StartsWith("ال", StringComparison.Ordinal) && word.Length > 2)
        {
            string root = word[2..];
            IReadOnlyList<string> rootCandidates = TransliterateCore(root);
            var prefixed = new List<string>();
            foreach (string r in rootCandidates)
            {
                prefixed.Add("al" + r);
                prefixed.Add("al-" + r);
            }

            if (prefixed.Count == 0)
            {
                string generic = GenericLetterTransliteration(root, useAlternates: false);
                prefixed.Add("al" + generic);
                prefixed.Add("al-" + generic);
            }

            return prefixed;
        }

        // 4. Generic letter-by-letter fallback, with a handful of extra
        //    candidates for words containing genuinely ambiguous letters.
        var results = new List<string> { GenericLetterTransliteration(word, useAlternates: false) };

        bool hasAmbiguousLetter = false;
        foreach (char c in word)
        {
            if (TransliterationTable.AmbiguousLetters.Contains(c))
            {
                hasAmbiguousLetter = true;
                break;
            }
        }

        if (hasAmbiguousLetter)
        {
            results.Add(GenericLetterTransliteration(word, useAlternates: true));
        }

        return results;
    }

    /// <summary>
    /// Maps each letter to its primary Latin option (or, when
    /// <paramref name="useAlternates"/> is true, its secondary option for
    /// letters in <see cref="TransliterationTable.AmbiguousLetters"/>).
    /// Cannot recover unwritten short vowels — see docs/DECISIONS.md.
    /// </summary>
    private static string GenericLetterTransliteration(string word, bool useAlternates)
    {
        var builder = new StringBuilder(word.Length);

        foreach (char c in word)
        {
            if (TransliterationTable.LetterOptions.TryGetValue(c, out string[]? options))
            {
                bool wantAlternate = useAlternates
                    && options.Length > 1
                    && TransliterationTable.AmbiguousLetters.Contains(c);

                builder.Append(wantAlternate ? options[1] : options[0]);
            }
            else if (!ArabicScript.IsArabicLetter(c))
            {
                // Already Latin/digit characters embedded in the word (rare) pass through.
                builder.Append(c);
            }

            // Unknown Arabic letters/marks that slipped past normalization are dropped.
        }

        return builder.ToString();
    }
}
