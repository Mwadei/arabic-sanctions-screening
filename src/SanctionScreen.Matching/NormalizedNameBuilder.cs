namespace SanctionScreen.Matching;

/// <summary>
/// Top-level entry point that takes a raw name string, in either Arabic or
/// Latin script, and produces a <see cref="NormalizedName"/> ready for
/// <see cref="TokenAligner"/>. Arabic-script input is routed through
/// <see cref="ArabicNormalizer"/> and <see cref="ArabicTransliterator"/>
/// (producing tokens with several candidate spellings each); Latin-script
/// input goes straight through <see cref="LatinNormalizer"/>.
/// </summary>
public static class NormalizedNameBuilder
{
    public static NormalizedName Build(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return new NormalizedName(Array.Empty<NameToken>(), WasArabicScript: false, RawInput: rawName ?? string.Empty);
        }

        return ArabicScript.ContainsArabicText(rawName)
            ? BuildFromArabic(rawName)
            : LatinNormalizer.Normalize(rawName);
    }

    private static NormalizedName BuildFromArabic(string rawName)
    {
        string normalized = ArabicNormalizer.Normalize(rawName);
        string[] words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var tokens = new List<NameToken>(words.Length);
        foreach (string word in words)
        {
            IReadOnlyList<string> candidates = ArabicTransliterator.Transliterate(word);
            if (candidates.Count == 0)
            {
                continue;
            }

            bool isConnector = LatinNormalizer.IsConnectorWord(candidates[0]);
            string rule = LatinNormalizer.DescribeStructuralRule(candidates[0]) ?? "arabic transliteration";

            tokens.Add(new NameToken(candidates, isConnector, rule));
        }

        return new NormalizedName(tokens, WasArabicScript: true, RawInput: rawName);
    }
}
