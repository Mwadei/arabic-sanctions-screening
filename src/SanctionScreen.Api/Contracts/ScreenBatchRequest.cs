using System.ComponentModel.DataAnnotations;

namespace SanctionScreen.Api.Contracts;

/// <summary>Request body for <c>POST /api/v1/screening/batch</c>: the same options as a single-name screen, applied uniformly to every name in the list.</summary>
public sealed class ScreenBatchRequest
{
    /// <summary>Names to screen, Arabic or Latin script. Capped at the server's configured maximum batch size (default 100).</summary>
    [Required]
    [MinLength(1)]
    public List<string> Names { get; set; } = new();

    public double? Threshold { get; set; }

    public string? EntityType { get; set; }

    public int? MaxResults { get; set; }
}
