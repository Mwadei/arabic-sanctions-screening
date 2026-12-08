using Microsoft.Extensions.DependencyInjection;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Application.Tests.Abstractions;

public sealed class DispatcherTests
{
    private sealed record PingCommand(string Message) : ICommand<string>;

    private sealed class PingCommandHandler : ICommandHandler<PingCommand, string>
    {
        public Task<string> HandleAsync(PingCommand command, CancellationToken cancellationToken)
            => Task.FromResult($"pong:{command.Message}");
    }

    private sealed record CountQuery(int Value) : IQuery<int>;

    private sealed class CountQueryHandler : IQueryHandler<CountQuery, int>
    {
        public Task<int> HandleAsync(CountQuery query, CancellationToken cancellationToken)
            => Task.FromResult(query.Value * 2);
    }

    [Fact]
    public async Task SendAsync_ResolvesAndInvokesTheRegisteredCommandHandler()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICommandHandler<PingCommand, string>, PingCommandHandler>();
        IServiceProvider provider = services.BuildServiceProvider();

        var dispatcher = new Dispatcher(provider);
        string result = await dispatcher.SendAsync(new PingCommand("hello"));

        Assert.Equal("pong:hello", result);
    }

    [Fact]
    public async Task SendAsync_ResolvesAndInvokesTheRegisteredQueryHandler()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IQueryHandler<CountQuery, int>, CountQueryHandler>();
        IServiceProvider provider = services.BuildServiceProvider();

        var dispatcher = new Dispatcher(provider);
        int result = await dispatcher.SendAsync(new CountQuery(21));

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task SendAsync_ThrowsAClearErrorWhenNoHandlerIsRegistered()
    {
        var services = new ServiceCollection();
        IServiceProvider provider = services.BuildServiceProvider();

        var dispatcher = new Dispatcher(provider);

        await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.SendAsync(new PingCommand("hello")));
    }
}
