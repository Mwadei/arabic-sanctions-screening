using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace SanctionScreen.Api.Auth;

/// <summary>
/// Enforces the brief's auth rule with plain middleware rather than a full
/// ASP.NET Core authentication handler/policy scheme: every
/// <c>/api/v1/*</c> route needs a valid <c>X-Api-Key</c> header, and
/// <c>POST /api/v1/lists/refresh</c> additionally needs a valid, separate
/// <c>X-Admin-Api-Key</c> header. Two static keys compared with
/// <see cref="CryptographicOperations.FixedTimeEquals"/> is the entire
/// requirement — a claims/policy-based authentication scheme would be far
/// more machinery than this needs (see docs/DECISIONS.md).
/// </summary>
public sealed class ApiKeyAuthMiddleware
{
    private const string ApiKeyHeader = "X-Api-Key";
    private const string AdminApiKeyHeader = "X-Admin-Api-Key";

    private readonly RequestDelegate _next;

    public ApiKeyAuthMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IOptions<ApiKeyOptions> options)
    {
        if (!context.Request.Path.StartsWithSegments("/api/v1"))
        {
            await _next(context);
            return;
        }

        ApiKeyOptions keys = options.Value;

        if (string.IsNullOrEmpty(keys.ApiKey))
        {
            await WriteProblemAsync(context, StatusCodes.Status500InternalServerError, "Server misconfiguration", "No API key is configured on the server.");
            return;
        }

        string? providedKey = context.Request.Headers[ApiKeyHeader].FirstOrDefault();
        if (string.IsNullOrEmpty(providedKey) || !ConstantTimeEquals(providedKey, keys.ApiKey))
        {
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, "Unauthorized", "Missing or invalid API key (X-Api-Key header).");
            return;
        }

        bool isRefreshRoute = HttpMethods.IsPost(context.Request.Method)
            && context.Request.Path.StartsWithSegments("/api/v1/lists/refresh");

        if (isRefreshRoute)
        {
            string? providedAdminKey = context.Request.Headers[AdminApiKeyHeader].FirstOrDefault();
            if (string.IsNullOrEmpty(keys.AdminApiKey)
                || string.IsNullOrEmpty(providedAdminKey)
                || !ConstantTimeEquals(providedAdminKey, keys.AdminApiKey))
            {
                await WriteProblemAsync(
                    context, StatusCodes.Status403Forbidden, "Forbidden",
                    "This operation requires a valid admin API key (X-Admin-Api-Key header).");
                return;
            }
        }

        await _next(context);
    }

    private static bool ConstantTimeEquals(string provided, string expected)
    {
        byte[] providedBytes = Encoding.UTF8.GetBytes(provided);
        byte[] expectedBytes = Encoding.UTF8.GetBytes(expected);
        return providedBytes.Length == expectedBytes.Length && CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes);
    }

    private static Task WriteProblemAsync(HttpContext context, int statusCode, string title, string detail)
    {
        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path,
        };

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";
        return context.Response.WriteAsJsonAsync(problem);
    }
}
