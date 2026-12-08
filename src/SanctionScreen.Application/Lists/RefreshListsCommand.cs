using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Application.Lists;

public sealed record RefreshListsCommand(string? Source) : ICommand<ImportSummary>;

public sealed class RefreshListsCommandHandler : ICommandHandler<RefreshListsCommand, ImportSummary>
{
    private static readonly HashSet<string> RecognizedSources = new(StringComparer.OrdinalIgnoreCase) { "synthetic", "ofac" };

    private readonly IListImportService _listImportService;

    public RefreshListsCommandHandler(IListImportService listImportService)
    {
        _listImportService = listImportService;
    }

    public Task<ImportSummary> HandleAsync(RefreshListsCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.Source) && !RecognizedSources.Contains(command.Source))
        {
            throw new ScreeningValidationException("source", $"'{command.Source}' is not a recognized list source (expected 'synthetic' or 'ofac').");
        }

        return _listImportService.RefreshAsync(command.Source, cancellationToken);
    }
}
