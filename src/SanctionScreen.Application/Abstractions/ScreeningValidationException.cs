namespace SanctionScreen.Application.Abstractions;

/// <summary>
/// Thrown by a command/query handler when its input fails validation (empty
/// name, threshold outside [0,1], batch too large, ...). Carries field-level
/// messages in the same shape ASP.NET Core's <c>ValidationProblemDetails</c>
/// uses, so <c>SanctionScreen.Api</c> can translate it straight into a 400
/// response without Application needing to know anything about HTTP or
/// ASP.NET Core — keeps validation logic in Application (testable with plain
/// xUnit, no web host) while controllers stay thin, per this phase's brief.
/// </summary>
public sealed class ScreeningValidationException : Exception
{
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public ScreeningValidationException(IReadOnlyDictionary<string, string[]> errors)
        : base("Request failed validation: " + string.Join("; ", errors.Select(e => $"{e.Key}: {string.Join(", ", e.Value)}")))
    {
        Errors = errors;
    }

    public ScreeningValidationException(string field, string message)
        : this(new Dictionary<string, string[]> { [field] = new[] { message } })
    {
    }
}
