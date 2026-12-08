using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Lists;
using SanctionScreen.Application.Tests.Fakes;

namespace SanctionScreen.Application.Tests.Lists;

public sealed class RefreshListsCommandHandlerTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("synthetic")]
    [InlineData("SYNTHETIC")]
    [InlineData("ofac")]
    public async Task Refresh_AcceptsRecognizedSourcesAndDelegatesToTheImportService(string? source)
    {
        var importService = new FakeListImportService();
        var handler = new RefreshListsCommandHandler(importService);

        ImportSummary result = await handler.HandleAsync(new RefreshListsCommand(source), CancellationToken.None);

        Assert.Equal(source, importService.LastRequestedSource);
        Assert.Equal(importService.Result, result);
    }

    [Fact]
    public async Task Refresh_RejectsAnUnrecognizedSource()
    {
        var handler = new RefreshListsCommandHandler(new FakeListImportService());

        var exception = await Assert.ThrowsAsync<ScreeningValidationException>(
            () => handler.HandleAsync(new RefreshListsCommand("not-a-real-source"), CancellationToken.None));

        Assert.Contains("source", exception.Errors.Keys);
    }
}
