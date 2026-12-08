using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Options;

namespace SanctionScreen.Application.Screening;

/// <summary>
/// Screens a list of names one at a time through the same
/// <see cref="NameScreeningEngine"/> the single-name endpoint uses — each
/// name gets its own candidate lookup, scoring pass, and
/// <c>ScreeningAudit</c> row, exactly as if it had been submitted one at a
/// time, just batched into a single HTTP call. The only behavior specific to
/// batching is the size cap (<see cref="ScreeningApiOptions.MaxBatchSize"/>),
/// checked before any name is screened.
/// </summary>
public sealed class ScreenBatchCommandHandler : ICommandHandler<ScreenBatchCommand, IReadOnlyList<ScreeningResult>>
{
    private readonly NameScreeningEngine _engine;
    private readonly ScreeningApiOptions _options;

    public ScreenBatchCommandHandler(NameScreeningEngine engine, ScreeningApiOptions options)
    {
        _engine = engine;
        _options = options;
    }

    public async Task<IReadOnlyList<ScreeningResult>> HandleAsync(ScreenBatchCommand command, CancellationToken cancellationToken)
    {
        if (command.Names is null || command.Names.Count == 0)
        {
            throw new ScreeningValidationException("names", "At least one name is required.");
        }

        if (command.Names.Count > _options.MaxBatchSize)
        {
            throw new ScreeningValidationException(
                "names", $"Batch contains {command.Names.Count} names, which exceeds the maximum of {_options.MaxBatchSize}.");
        }

        var results = new List<ScreeningResult>(command.Names.Count);
        foreach (string name in command.Names)
        {
            ScreeningResult result = await _engine.ScreenAsync(
                name, command.Threshold, command.EntityType, dateOfBirth: null, nationality: null, command.MaxResults, cancellationToken);
            results.Add(result);
        }

        return results;
    }
}
