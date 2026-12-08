using System.Text.Json;

namespace SanctionScreen.Api.IntegrationTests;

/// <summary>
/// The API serializes responses with ASP.NET Core's default camelCase
/// policy (queryName, thresholdUsed, ...), while the real response record
/// types this suite deserializes into directly (<c>SanctionScreen.Application</c>'s
/// <c>ScreeningResult</c>, <c>EntityDetail</c>, etc.) use PascalCase property
/// names — reusing those real contract types (rather than duplicating a
/// second set of test-only DTOs) just needs case-insensitive matching.
/// </summary>
internal static class TestJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
