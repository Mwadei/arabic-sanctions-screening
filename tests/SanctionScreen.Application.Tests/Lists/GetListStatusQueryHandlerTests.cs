using SanctionScreen.Application.Abstractions;
using SanctionScreen.Application.Lists;
using SanctionScreen.Application.Tests.Fakes;

namespace SanctionScreen.Application.Tests.Lists;

public sealed class GetListStatusQueryHandlerTests
{
    [Fact]
    public async Task GetStatus_ReturnsWhateverTheRepositoryReports()
    {
        var entries = new[]
        {
            new ListStatusEntry("SYNTHETIC", "Succeeded", 50, DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow),
            new ListStatusEntry("OFAC-SDN", "Succeeded", 19568, DateTime.UtcNow.AddHours(-2), DateTime.UtcNow.AddHours(-1)),
        };

        var handler = new GetListStatusQueryHandler(new FakeListStatusRepository(entries));

        IReadOnlyList<ListStatusEntry> result = await handler.HandleAsync(new GetListStatusQuery(), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal("SYNTHETIC", result[0].SourceList);
    }
}
