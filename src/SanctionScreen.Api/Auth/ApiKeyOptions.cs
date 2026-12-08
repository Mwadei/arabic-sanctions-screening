namespace SanctionScreen.Api.Auth;

/// <summary>
/// The two configured API keys. Bound from the "ApiKeys" configuration
/// section — real values come from user-secrets locally or environment
/// variables in any other environment, never from a committed appsettings
/// file (see docs/DECISIONS.md and appsettings.json's own comment).
/// </summary>
public sealed class ApiKeyOptions
{
    public const string SectionName = "ApiKeys";

    /// <summary>Required via the <c>X-Api-Key</c> header on every <c>/api/v1/*</c> route.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Required, in addition to <see cref="ApiKey"/>, via the
    /// <c>X-Admin-Api-Key</c> header on <c>POST /api/v1/lists/refresh</c> —
    /// a separate, distinct value from <see cref="ApiKey"/>, not a superset
    /// or alternative of it.
    /// </summary>
    public string AdminApiKey { get; set; } = string.Empty;
}
