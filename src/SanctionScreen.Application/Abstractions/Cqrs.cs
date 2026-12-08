namespace SanctionScreen.Application.Abstractions;

/// <summary>
/// Marker for a request that changes state (or has a side effect worth
/// tracking, such as writing an audit row) and returns <typeparamref name="TResult"/>.
/// Screening calls are modeled as commands even though their main output is
/// data, because every one of them writes a <c>ScreeningAudit</c> row as a
/// side effect — see docs/DECISIONS.md.
/// </summary>
public interface ICommand<TResult>;

/// <summary>Marker for a pure read with no side effect, returning <typeparamref name="TResult"/>.</summary>
public interface IQuery<TResult>;

public interface ICommandHandler<in TCommand, TResult> where TCommand : ICommand<TResult>
{
    Task<TResult> HandleAsync(TCommand command, CancellationToken cancellationToken);
}

public interface IQueryHandler<in TQuery, TResult> where TQuery : IQuery<TResult>
{
    Task<TResult> HandleAsync(TQuery query, CancellationToken cancellationToken);
}

/// <summary>
/// Small hand-rolled dispatcher: resolves the single registered handler for a
/// command/query's concrete type and invokes it. Deliberately not MediatR
/// (ruled out in Phase 1's plan) — this is the entire mediator pattern this
/// project needs, and it needs no NuGet package at all.
/// </summary>
public interface IDispatcher
{
    Task<TResult> SendAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default);

    Task<TResult> SendAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default);
}
