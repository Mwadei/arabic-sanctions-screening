using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using SanctionScreen.Api.Controllers;

namespace SanctionScreen.Api.Swagger;

/// <summary>
/// Sets concrete request-body examples on the two screening operations,
/// built from real entities in <c>data/sample/synthetic-list.csv</c> (SYN-001
/// and SYN-003) so "Try it out" in Swagger UI demonstrates an actual
/// Arabic-transliteration match rather than a placeholder "string" value —
/// the brief's explicit ask for "working example requests/responses that
/// actually work against the synthetic list."
/// </summary>
public sealed class ScreeningExamplesOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.MethodInfo.DeclaringType != typeof(ScreeningController))
        {
            return;
        }

        if (operation.RequestBody?.Content is not { } content
            || !content.TryGetValue("application/json", out IOpenApiMediaType? mediaTypeValue)
            || mediaTypeValue is not OpenApiMediaType mediaType)
        {
            return;
        }

        if (context.MethodInfo.Name == nameof(ScreeningController.ScreenName))
        {
            mediaType.Example = new JsonObject
            {
                ["name"] = "Mohamad Al Rashidi",
                ["threshold"] = 0.85,
                ["maxResults"] = 10,
            };
        }
        else if (context.MethodInfo.Name == nameof(ScreeningController.ScreenBatch))
        {
            mediaType.Example = new JsonObject
            {
                ["names"] = new JsonArray("Mohamad Al Rashidi", "Abdul Rahman Al-Qahtani"),
                ["threshold"] = 0.85,
            };
        }
    }
}
