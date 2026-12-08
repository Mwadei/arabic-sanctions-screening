namespace SanctionScreen.Api.RateLimiting;

/// <summary>Bound from the "RateLimiting" configuration section. One fixed window per API key (or IP address, if no key was presented).</summary>
public sealed class RateLimitOptions
{
    public const string SectionName = "RateLimiting";

    public int PermitLimit { get; set; } = 30;

    public int WindowSeconds { get; set; } = 10;

    public int QueueLimit { get; set; } = 0;
}
