namespace SanctionScreen.Matching;

/// <summary>
/// Hand-written Jaro-Winkler string similarity, tuned for Arabic-origin
/// names.
///
/// Standard Jaro-Winkler treats characters as either equal or not. For
/// Latinized Arabic names that is too strict: Arabic short vowels (fatha,
/// damma, kasra) have no single fixed Latin spelling, so the same name
/// routinely appears with "a" in one source and "e" in another ("Mohamed"
/// vs "Mohammed" after double-letter collapsing still differ, "Khaled" vs
/// "Khalid"), or "o" in one and "u" in another ("Hussein" vs "Husain"). A
/// plain character-equality Jaro-Winkler scores these meaningfully-the-same
/// names as only "fairly similar" rather than "the same name" — exactly
/// the gap this project exists to close.
///
/// This implementation keeps the standard Jaro-Winkler algorithm exactly as
/// published, but swaps the character-equality test for a small, explicit
/// set of vowel-confusability pairs that are genuinely interchangeable in
/// everyday Arabic-to-Latin transliteration: a↔e, e↔i, o↔u. These are
/// applied pairwise (not as transitive equivalence classes), so a direct
/// comparison of two strings never equates, say, 'a' and 'i' just because
/// both separately pair with 'e' — see docs/DECISIONS.md for the full
/// reasoning and the trade-offs this introduces.
/// </summary>
public static class JaroWinkler
{
    private const double PrefixScalingFactor = 0.1;
    private const int MaxPrefixLength = 4;

    private static readonly HashSet<(char, char)> VowelConfusionPairs = BuildVowelConfusionPairs();

    /// <summary>
    /// Jaro-Winkler similarity between two already-normalized strings, in
    /// the range [0, 1]. Case-sensitive — callers are expected to pass
    /// already-lowercased, normalized tokens.
    /// </summary>
    public static double Similarity(string a, string b)
    {
        if (a.Length == 0 && b.Length == 0)
        {
            return 1.0;
        }

        if (a.Length == 0 || b.Length == 0)
        {
            return 0.0;
        }

        double jaro = JaroSimilarity(a, b);

        int prefixLength = CommonPrefixLength(a, b);
        return jaro + (prefixLength * PrefixScalingFactor * (1 - jaro));
    }

    private static double JaroSimilarity(string a, string b)
    {
        if (a == b)
        {
            return 1.0;
        }

        int matchWindow = Math.Max(0, (Math.Max(a.Length, b.Length) / 2) - 1);

        bool[] aMatched = new bool[a.Length];
        bool[] bMatched = new bool[b.Length];
        int matches = 0;

        for (int i = 0; i < a.Length; i++)
        {
            int start = Math.Max(0, i - matchWindow);
            int end = Math.Min(b.Length - 1, i + matchWindow);

            for (int j = start; j <= end; j++)
            {
                if (bMatched[j])
                {
                    continue;
                }

                if (!CharsEqual(a[i], b[j]))
                {
                    continue;
                }

                aMatched[i] = true;
                bMatched[j] = true;
                matches++;
                break;
            }
        }

        if (matches == 0)
        {
            return 0.0;
        }

        // Count transpositions: walk both strings' matched characters in
        // their original order and count how many positions disagree.
        var aMatchedChars = new List<char>(matches);
        var bMatchedChars = new List<char>(matches);

        for (int i = 0; i < a.Length; i++)
        {
            if (aMatched[i])
            {
                aMatchedChars.Add(a[i]);
            }
        }

        for (int j = 0; j < b.Length; j++)
        {
            if (bMatched[j])
            {
                bMatchedChars.Add(b[j]);
            }
        }

        int transpositions = 0;
        for (int k = 0; k < aMatchedChars.Count; k++)
        {
            if (!CharsEqual(aMatchedChars[k], bMatchedChars[k]))
            {
                transpositions++;
            }
        }

        transpositions /= 2;

        double m = matches;
        return ((m / a.Length) + (m / b.Length) + ((m - transpositions) / m)) / 3.0;
    }

    private static int CommonPrefixLength(string a, string b)
    {
        int max = Math.Min(MaxPrefixLength, Math.Min(a.Length, b.Length));
        int length = 0;
        for (int i = 0; i < max; i++)
        {
            if (!CharsEqual(a[i], b[i]))
            {
                break;
            }

            length++;
        }

        return length;
    }

    private static bool CharsEqual(char x, char y)
    {
        if (x == y)
        {
            return true;
        }

        return VowelConfusionPairs.Contains((x, y)) || VowelConfusionPairs.Contains((y, x));
    }

    private static HashSet<(char, char)> BuildVowelConfusionPairs()
    {
        return new HashSet<(char, char)>
        {
            ('a', 'e'),
            ('e', 'i'),
            ('o', 'u'),
        };
    }
}
