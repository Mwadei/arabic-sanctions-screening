using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Application.Tests.Fakes;

public sealed class FakeListImportService : IListImportService
{
    public string? LastRequestedSource { get; private set; }

    public ImportSummary Result { get; set; } = new(1, "SYNTHETIC", 50, 120, 300);

    public Task<ImportSummary> RefreshAsync(string? source, CancellationToken cancellationToken = default)
    {
        LastRequestedSource = source;
        return Task.FromResult(Result);
    }
}
