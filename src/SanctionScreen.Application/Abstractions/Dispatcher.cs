using System.Reflection;

namespace SanctionScreen.Application.Abstractions;

/// <summary>
/// Resolves <c>ICommandHandler&lt;TCommand, TResult&gt;</c>/<c>IQueryHandler&lt;TQuery, TResult&gt;</c>
/// from the plain <see cref="IServiceProvider"/> handed to it and invokes it via
/// reflection. Depends only on the base-class-library <see cref="IServiceProvider"/>
/// (not <c>Microsoft.Extensions.DependencyInjection.Abstractions</c>'
/// <c>GetRequiredService</c> extension) so this project adds no NuGet package
/// at all for its CQRS plumbing — see docs/DECISIONS.md.
/// </summary>
public sealed class Dispatcher : IDispatcher
{
    private readonly IServiceProvider _serviceProvider;

    public Dispatcher(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public Task<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
        => InvokeHandlerAsync<TResult>(typeof(ICommandHandler<,>), command, cancellationToken);

    public Task<TResult> SendAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default)
        => InvokeHandlerAsync<TResult>(typeof(IQueryHandler<,>), query, cancellationToken);

    private Task<TResult> InvokeHandlerAsync<TResult>(Type openHandlerType, object request, CancellationToken cancellationToken)
    {
        Type handlerType = openHandlerType.MakeGenericType(request.GetType(), typeof(TResult));

        object handler = _serviceProvider.GetService(handlerType)
            ?? throw new InvalidOperationException(
                $"No handler registered for {request.GetType().Name} (expected an {handlerType.Name} in the service collection).");

        MethodInfo method = handlerType.GetMethod("HandleAsync")
            ?? throw new InvalidOperationException($"{handlerType} does not declare HandleAsync.");

        var resultTask = (Task<TResult>?)method.Invoke(handler, new[] { request, cancellationToken });
        return resultTask ?? throw new InvalidOperationException($"{handlerType} returned a null task.");
    }
}
