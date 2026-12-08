namespace SanctionScreen.Application.Options;

/// <summary>
/// Tunable defaults for the screening endpoints, bound from configuration
/// ("Screening" section) by <c>SanctionScreen.Api</c>'s composition root and
/// handed to the handlers as a plain instance — not <c>IOptions&lt;T&gt;</c>,
/// so this project stays free of any <c>Microsoft.Extensions.Options</c>
/// package reference (see docs/DECISIONS.md: Application takes zero NuGet
/// packages this phase, same principle as <c>SanctionScreen.Matching</c>'s
/// own zero-dependency stance). Distinct from
/// <see cref="SanctionScreen.Matching.ScoringOptions"/>, which tunes the
/// matching algorithm itself, not the API surface around it.
/// </summary>
public sealed class ScreeningApiOptions
{
    public const string SectionName = "Screening";

    /// <summary>Match threshold used when a screening request doesn't supply its own.</summary>
    public double DefaultThreshold { get; set; } = 0.85;

    /// <summary>How many ranked results a screening request returns when it doesn't supply its own <c>maxResults</c>.</summary>
    public int DefaultMaxResults { get; set; } = 10;

    /// <summary>
    /// Upper bound on the candidate pool size fetched from
    /// <c>usp_GetCandidatesByPhoneticKeys</c> before scoring — a performance
    /// cap, independent of (and typically larger than) <see cref="DefaultMaxResults"/>.
    /// As of migration 005 this cap applies PER requested phonetic key, not
    /// globally across every key a name's tokens produce combined — see
    /// docs/DECISIONS.md for why (a popular key used to be able to crowd a
    /// genuine match reachable only through a different, rarer key entirely
    /// out of the pool).
    /// </summary>
    public int MaxCandidatePoolSize { get; set; } = 200;

    /// <summary>Maximum number of names a single batch screening request may contain — the brief's "capped at a configurable max (default 100)".</summary>
    public int MaxBatchSize { get; set; } = 100;
}
