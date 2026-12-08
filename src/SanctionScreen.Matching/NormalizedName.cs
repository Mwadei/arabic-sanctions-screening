namespace SanctionScreen.Matching;

/// <summary>
/// One position in a normalized name. Usually a single accepted spelling,
/// but a token produced from Arabic input carries every plausible
/// transliteration of that word as alternate <see cref="Spellings"/> — the
/// alignment stage picks whichever spelling scores best against the other
/// side of the comparison.
/// </summary>
/// <param name="Spellings">
/// One or more normalized Latin spellings for this token position. Always
/// has at least one entry; an Arabic-origin token typically has several.
/// </param>
/// <param name="IsConnector">
/// True for low-weight connector words (bin, ibn, bint, abu, ben) that
/// should always be kept in the token list but should never dominate the
/// score the way a surname does.
/// </param>
/// <param name="Rule">
/// Which normalization rule produced this token's canonical form, used by
/// <see cref="MatchExplainer"/> to describe why two tokens were considered
/// equivalent (e.g. "abd-prefix canonicalization", "definite article
/// handling").
/// </param>
public sealed record NameToken(IReadOnlyList<string> Spellings, bool IsConnector, string Rule)
{
    /// <summary>The primary (first) spelling — used for display purposes.</summary>
    public string Primary => Spellings[0];
}

/// <summary>
/// A full person/company name after normalization: an ordered list of
/// <see cref="NameToken"/>s plus whether the original input was Arabic
/// script (useful for the match explanation).
/// </summary>
/// <param name="Tokens">Tokens in their original order.</param>
/// <param name="WasArabicScript">True if the raw input contained Arabic letters.</param>
/// <param name="RawInput">The original, un-normalized input string.</param>
public sealed record NormalizedName(IReadOnlyList<NameToken> Tokens, bool WasArabicScript, string RawInput);
