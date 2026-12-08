using System.Text;

namespace SanctionScreen.Matching;

/// <summary>
/// Generates a short Soundex/Metaphone-style phonetic key for a normalized
/// Latin-script name token, intended for fast candidate lookup in a large
/// list (e.g. "find every sanctions-list entry whose surname sounds roughly
/// like this one before running the expensive Jaro-Winkler comparison on
/// each of them"). This key is deliberately lossy — it is only ever used to
/// shrink a candidate pool, never as part of the final match score. See
/// <see cref="Scorer"/>, which never reads this class.
///
/// Algorithm: keep the first letter of the word untouched (it anchors the
/// bucket), then for every remaining letter, merge well-known
/// Arabic-transliteration consonant confusions together (q/k/g, kh/h,
/// dh/z/d, th/s/t) and drop every vowel, consecutive duplicate codes, and
/// everything after the fourth resulting code — classic Soundex-style
/// truncation to keep keys short and bucket sizes reasonable.
/// </summary>
public static class PhoneticKeyGenerator
{
    private const int MaxKeyLength = 5; // first letter + up to 4 consonant codes

    // Multi-letter consonant clusters, checked before single letters.
    private static readonly (string Cluster, char Code)[] ClusterCodes =
    {
        ("kh", 'H'),
        ("gh", 'G'),
        ("sh", 'S'),
        ("th", 'T'),
        ("dh", 'D'),
    };

    private static readonly Dictionary<char, char> LetterCodes = new()
    {
        ['q'] = 'K', // q/k/g merge group
        ['k'] = 'K',
        ['g'] = 'K',
        ['h'] = 'H', // separate kh/h merge group (see the "kh" cluster below)
        ['d'] = 'D',
        ['z'] = 'D',
        ['t'] = 'T',
        ['s'] = 'T',
        ['b'] = 'B',
        ['p'] = 'B',
        ['f'] = 'F',
        ['v'] = 'F',
        ['j'] = 'J',
        ['l'] = 'L',
        ['m'] = 'M',
        ['n'] = 'N',
        ['r'] = 'R',
        ['w'] = 'W',
        ['y'] = 'Y',
        ['x'] = 'K',
        ['c'] = 'K',
    };

    private static readonly HashSet<char> Vowels = new() { 'a', 'e', 'i', 'o', 'u' };

    /// <summary>Generates the phonetic key for one normalized name token.</summary>
    public static string GenerateKey(string normalizedToken)
    {
        if (string.IsNullOrEmpty(normalizedToken))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(MaxKeyLength);
        builder.Append(char.ToUpperInvariant(normalizedToken[0]));

        char lastCode = '\0';
        int i = 1;
        while (i < normalizedToken.Length && builder.Length < MaxKeyLength)
        {
            char code;
            int consumed;

            if (TryMatchCluster(normalizedToken, i, out char clusterCode, out int clusterLength))
            {
                code = clusterCode;
                consumed = clusterLength;
            }
            else if (Vowels.Contains(normalizedToken[i]))
            {
                i++;
                continue;
            }
            else if (LetterCodes.TryGetValue(normalizedToken[i], out char letterCode))
            {
                code = letterCode;
                consumed = 1;
            }
            else
            {
                // Unknown character (shouldn't normally happen for
                // already-normalized input) — skip it.
                i++;
                continue;
            }

            if (code != lastCode)
            {
                builder.Append(code);
                lastCode = code;
            }

            i += consumed;
        }

        return builder.ToString();
    }

    private static bool TryMatchCluster(string token, int index, out char code, out int length)
    {
        foreach ((string cluster, char clusterCode) in ClusterCodes)
        {
            if (index + cluster.Length <= token.Length
                && string.CompareOrdinal(token, index, cluster, 0, cluster.Length) == 0)
            {
                code = clusterCode;
                length = cluster.Length;
                return true;
            }
        }

        code = '\0';
        length = 0;
        return false;
    }
}
