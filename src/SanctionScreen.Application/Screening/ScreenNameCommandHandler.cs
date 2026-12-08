using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Application.Screening;

public sealed class ScreenNameCommandHandler : ICommandHandler<ScreenNameCommand, ScreeningResult>
{
    private readonly NameScreeningEngine _engine;

    public ScreenNameCommandHandler(NameScreeningEngine engine)
    {
        _engine = engine;
    }

    public Task<ScreeningResult> HandleAsync(ScreenNameCommand command, CancellationToken cancellationToken)
    {
        return _engine.ScreenAsync(
            command.Name,
            command.Threshold,
            command.EntityType,
            command.DateOfBirth,
            command.Nationality,
            command.MaxResults,
            cancellationToken);
    }
}
