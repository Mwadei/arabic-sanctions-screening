using System.Text;

namespace SanctionScreen.Matching;

/// <summary>
/// Normalizes Latin-script name text (either typed directly by a user, or
/// produced as a transliteration candidate by <see cref="ArabicTransliterator"/>):
/// lowercases, strips punctuation (treating '-' and ''' as token
/// separators), folds a handful of digraphs that vary between
/// transliteration conventions (ou/oo→u, ee→i, ph→f), collapses doubled
/// letters, canonicalizes "abd"/definite-article compounds so their many
/// spellings converge on one token, and tags bin/ibn/bint/abu/ben as
/// low-weight connector words that are always kept, never dropped.
/// </summary>
public static class LatinNormalizer
{
    private static readonly char[] Separators = { ' ', '\t', '\n', '\r', '-', '\'', '’', '`' };

    private static readonly HashSet<string> Connectors = new(StringComparer.Ordinal)
    {
        "bin", "ibn", "bint", "abu", "ben",
    };

    // Longest match first: "ul"/"el"/"al" (2-character glue) must be tried
    // before the bare single-character "u"/"i" fallback, or they would
    // never be reached.
    private static readonly string[] AbdGlueInfixes = { "ul", "el", "al", "u", "i" };

    /// <summary>Normalizes a full Latin-script name into ordered tokens.</summary>
    public static NormalizedName Normalize(string input)
    {
        List<NameToken> tokens = BuildTokens(input);
        return new NormalizedName(tokens, WasArabicScript: false, RawInput: input);
    }

    /// <summary>
    /// Normalizes a single word (typically a transliteration candidate
    /// produced by <see cref="ArabicTransliterator"/>) down to one
    /// canonical string, reusing the same cleanup and compound
    /// canonicalization rules as <see cref="Normalize"/>. A candidate that
    /// is itself a compound (e.g. "al-qahtani") collapses to one joined
    /// token, same as it would coming from raw Latin input.
    /// </summary>
    internal static string NormalizeSingleToken(string word)
    {
        List<NameToken> tokens = BuildTokens(word);
        if (tokens.Count == 0)
        {
            return string.Empty;
        }

        if (tokens.Count == 1)
        {
            return tokens[0].Primary;
        }

        // Defensive fallback: a candidate word should never split into more
        // than one real token, but if it somehow did, join everything
        // together rather than silently dropping part of the word.
        var builder = new StringBuilder();
        foreach (NameToken token in tokens)
        {
            builder.Append(token.Primary);
        }

        return builder.ToString();
    }

    /// <summary>True if the given already-canonicalized word is a recognized low-weight connector.</summary>
    internal static bool IsConnectorWord(string canonicalWord) => Connectors.Contains(canonicalWord);

    /// <summary>
    /// Returns which structural rule a canonical word's shape reflects
    /// ("abd-prefix canonicalization" or "definite article handling"), or
    /// null if neither applies. Used to label tokens produced from Arabic
    /// transliteration candidates, which skip <see cref="BuildTokens"/> but
    /// still go through the same per-word canonicalization inside
    /// <see cref="NormalizeSingleToken"/>.
    /// </summary>
    internal static string? DescribeStructuralRule(string canonicalWord)
    {
        if (canonicalWord.StartsWith("abd", StringComparison.Ordinal) && canonicalWord.Length > 3)
        {
            return "abd-prefix canonicalization";
        }

        if (canonicalWord.StartsWith("al", StringComparison.Ordinal) && canonicalWord.Length > 2)
        {
            return "definite article handling";
        }

        return null;
    }

    private static List<NameToken> BuildTokens(string input)
    {
        var result = new List<NameToken>();
        if (string.IsNullOrWhiteSpace(input))
        {
            return result;
        }

        string[] rawPieces = input.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        var cleaned = new List<string>(rawPieces.Length);
        foreach (string piece in rawPieces)
        {
            string c = BasicClean(piece);
            if (c.Length > 0)
            {
                cleaned.Add(c);
            }
        }

        int i = 0;
        while (i < cleaned.Count)
        {
            string current = cleaned[i];

            bool isBareAbd = current == "abd";
            bool isAbdGlueOnlyFragment = IsAbdGlueOnlyFragment(current);

            if ((isBareAbd || isAbdGlueOnlyFragment) && i + 1 < cleaned.Count)
            {
                // "Abd" + "al"/"el" + root, as three separate words
                // (e.g. "Abd al-Rahman" after hyphen-splitting).
                if (isBareAbd && i + 2 < cleaned.Count && (cleaned[i + 1] == "al" || cleaned[i + 1] == "el"))
                {
                    string combined = CanonicalizeAbdPrefix("abd" + cleaned[i + 1] + cleaned[i + 2]);
                    result.Add(new NameToken(new[] { combined }, false, "abd-prefix canonicalization"));
                    i += 3;
                    continue;
                }

                // Either bare "Abd" + root ("Abd Rahman"), or the glue
                // already glued onto "abd" with the root as the next word
                // ("Abdel Rahman", "Abdul Rahman") — both just concatenate
                // the current fragment with the following word.
                string combinedNoArticle = CanonicalizeAbdPrefix(current + cleaned[i + 1]);
                result.Add(new NameToken(new[] { combinedNoArticle }, false, "abd-prefix canonicalization"));
                i += 2;
                continue;
            }

            if ((current == "al" || current == "el") && i + 1 < cleaned.Count)
            {
                string combined = "al" + cleaned[i + 1];
                result.Add(new NameToken(new[] { combined }, false, "definite article handling"));
                i += 2;
                continue;
            }

            result.Add(BuildSingleToken(current));
            i++;
        }

        return result;
    }

    private static NameToken BuildSingleToken(string token)
    {
        if (Connectors.Contains(token))
        {
            return new NameToken(new[] { token }, true, "connector word");
        }

        if (token.StartsWith("abd", StringComparison.Ordinal) && token.Length > 3)
        {
            return new NameToken(new[] { CanonicalizeAbdPrefix(token) }, false, "abd-prefix canonicalization");
        }

        if (token.StartsWith("al", StringComparison.Ordinal) && token.Length > 2)
        {
            return new NameToken(new[] { token }, false, "definite article handling");
        }

        if (token.StartsWith("el", StringComparison.Ordinal) && token.Length > 2)
        {
            return new NameToken(new[] { "al" + token[2..] }, false, "definite article handling");
        }

        return new NameToken(new[] { token }, false, "latin normalization");
    }

    /// <summary>
    /// True for a token that is "abd" plus nothing but a recognized glue
    /// infix (e.g. "abdel", "abdul", "abdal") with no root left over — a
    /// sign that the name was typed as two words with the glue stuck to
    /// "abd" ("Abdel Rahman") rather than three words ("Abd al-Rahman") or
    /// one fully glued word ("Abdelrahman"). The following word is the
    /// root in this case.
    /// </summary>
    private static bool IsAbdGlueOnlyFragment(string token)
    {
        if (!token.StartsWith("abd", StringComparison.Ordinal) || token.Length <= 3)
        {
            return false;
        }

        string remainder = token[3..];
        return Array.IndexOf(AbdGlueInfixes, remainder) >= 0;
    }

    /// <summary>
    /// Strips a recognized glue infix ("ul", "el", "al", "u", "i") between
    /// "abd" and the root name, so abdul-/abdel-/abdal-/abdu(r)-/abdi- all
    /// converge on the same "abd" + root canonical form. See
    /// docs/DECISIONS.md for the reasoning.
    /// </summary>
    private static string CanonicalizeAbdPrefix(string token)
    {
        if (!token.StartsWith("abd", StringComparison.Ordinal) || token.Length <= 3)
        {
            return token;
        }

        string remainder = token[3..];
        foreach (string infix in AbdGlueInfixes)
        {
            if (remainder.Length > infix.Length && remainder.StartsWith(infix, StringComparison.Ordinal))
            {
                return "abd" + remainder[infix.Length..];
            }
        }

        return "abd" + remainder;
    }

    private static string BasicClean(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (char c in raw)
        {
            char lower = char.ToLowerInvariant(c);
            if (lower is >= 'a' and <= 'z')
            {
                sb.Append(lower);
            }

            // Any other character (stray punctuation, digits, etc.) is
            // silently dropped — names are compared on their letters only.
        }

        string s = sb.ToString();
        s = s.Replace("ou", "u").Replace("oo", "u");
        s = s.Replace("ee", "i");
        s = s.Replace("ph", "f");
        s = CollapseDoubledLetters(s);
        return s;
    }

    private static string CollapseDoubledLetters(string s)
    {
        if (s.Length == 0)
        {
            return s;
        }

        var sb = new StringBuilder(s.Length);
        sb.Append(s[0]);
        for (int i = 1; i < s.Length; i++)
        {
            if (s[i] != s[i - 1])
            {
                sb.Append(s[i]);
            }
        }

        return sb.ToString();
    }
}
