using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace SanctionScreen.Api.Contracts;

/// <summary>
/// Request body for <c>POST /api/v1/screening/name</c>. <see cref="Name"/>'s
/// default value is an alternate Latin transliteration of the synthetic
/// list's SYN-001 entity (محمد الرشيدي / "Mohammed Al-Rashidi") — Swagger UI
/// pre-fills it, so "Try it out" with no changes is already a real request
/// that matches a real synthetic-list entity.
/// </summary>
public sealed class ScreenNameRequest
{
    /// <summary>The name to screen, Arabic or Latin script.</summary>
    [Required]
    [DefaultValue("Mohamad Al Rashidi")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Match threshold in [0, 1]. Defaults to the server's configured default (0.85) when omitted.</summary>
    public double? Threshold { get; set; }

    /// <summary>Restrict candidates to one entity type: Person, Company, Vessel, or Aircraft.</summary>
    public string? EntityType { get; set; }

    /// <summary>Optional secondary signal: boosts the score slightly when it matches a candidate's recorded date of birth.</summary>
    public DateOnly? DateOfBirth { get; set; }

    /// <summary>Optional secondary signal: boosts the score slightly when it matches a candidate's recorded nationality.</summary>
    public string? Nationality { get; set; }

    /// <summary>Maximum number of ranked results to return. Defaults to the server's configured default (10) when omitted.</summary>
    public int? MaxResults { get; set; }
}
