using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Api.ErrorHandling;

/// <summary>
/// Global exception handler: turns a <see cref="ScreeningValidationException"/>
/// thrown by any Application handler into a 400 <see cref="ValidationProblemDetails"/>
/// response (field name -> messages), and anything else into a generic 500
/// <see cref="ProblemDetails"/> that doesn't leak internal detail. Keeps
/// controllers thin — they never need a try/catch of their own.
/// </summary>
public static class ValidationExceptionHandling
{
    public static void UseScreeningExceptionHandling(this IApplicationBuilder app)
    {
        app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
        {
            Exception? error = context.Features.Get<IExceptionHandlerFeature>()?.Error;

            if (error is ScreeningValidationException validationException)
            {
                var problem = new ValidationProblemDetails(validationException.Errors.ToDictionary(e => e.Key, e => e.Value))
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Validation failed",
                    Instance = context.Request.Path,
                };

                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                context.Response.ContentType = "application/problem+json";
                await context.Response.WriteAsJsonAsync(problem);
                return;
            }

            var genericProblem = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Instance = context.Request.Path,
            };

            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(genericProblem);
        }));
    }
}
