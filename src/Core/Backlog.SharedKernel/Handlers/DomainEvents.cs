using JSdotNet.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.SharedKernel.Handlers;

/// <summary>What every event handler shares; a handler implements <see cref="IDomainEventHandler{TEvent}"/>.</summary>
public interface IDomainEventHandler
{
    /// <summary>Handles <paramref name="domainEvent"/>; a <see cref="Failure"/> refuses the command.</summary>
    /// <param name="domainEvent">The event.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    Task<Result> Handle(IDomainEvent domainEvent, CancellationToken cancellationToken);
}

/// <summary>
/// Reacts to one domain event: inside the unit of work of the command that raised it, so the
/// reaction commits with the command or not at all; or after the commit, through the outbox, when
/// the class carries <see cref="DurableAttribute"/>.
/// </summary>
/// <remarks>The same shape as app-defaults' <c>JSdotNet.Handlers</c> package.
/// Decision: local ADR 0086 §6</remarks>
/// <typeparam name="TEvent">The event.</typeparam>
public interface IDomainEventHandler<in TEvent> : IDomainEventHandler
    where TEvent : IDomainEvent
{
    /// <summary>Handles <paramref name="domainEvent"/>; a <see cref="Failure"/> refuses the command.</summary>
    /// <param name="domainEvent">The event.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    Task<Result> Handle(TEvent domainEvent, CancellationToken cancellationToken);

    Task<Result> IDomainEventHandler.Handle(IDomainEvent domainEvent, CancellationToken cancellationToken) =>
        Handle((TEvent)domainEvent, cancellationToken);
}

/// <summary>
/// Marks an event handler that runs after the commit, through the outbox: a reaction that must not
/// be lost and cannot run inside the transaction, such as a call to another system. It runs at least
/// once, so it is idempotent.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class DurableAttribute : Attribute;

/// <summary>A registered <see cref="DurableAttribute"/> handler, as the outbox dispatcher runs it.</summary>
/// <param name="Service">The <see cref="IDomainEventHandler{TEvent}"/> it is registered as.</param>
/// <param name="Implementation">The handler's class; its full name keys its outbox rows.</param>
public sealed record DurableHandler(Type Service, Type Implementation)
{
    /// <summary>The event the handler takes.</summary>
    public Type Event => Service.GenericTypeArguments[0];
}

/// <summary>
/// Writes the outbox row of a <see cref="DurableAttribute"/> handler in the current unit of work's
/// transaction, so it commits with the command or not at all. A command in no unit of work over the
/// outbox's store, such as one marked <see cref="OutsideUnitOfWorkAttribute"/>, has its row committed
/// at once, as each of its other writes is.
/// </summary>
public interface IOutboxWriter
{
    /// <summary>Queues <paramref name="domainEvent"/> for <paramref name="handler"/>.</summary>
    /// <param name="domainEvent">The event.</param>
    /// <param name="handler">The durable handler's class.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task AddAsync(IDomainEvent domainEvent, Type handler, CancellationToken cancellationToken);
}

/// <summary>Registers a module's domain event handlers.</summary>
public static class DomainEventHandlers
{
    /// <summary>
    /// Registers the event handlers <paramref name="register"/> adds, each under its
    /// <see cref="IDomainEventHandler{TEvent}"/>, and a <see cref="DurableHandler"/> for every one
    /// whose class carries <see cref="DurableAttribute"/>: the host's outbox dispatcher runs those.
    /// With none, the host keeps no outbox.
    /// </summary>
    /// <param name="services">The host's services.</param>
    /// <param name="register">Adds this module's event handlers, by type.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddEventHandlers(this IServiceCollection services, Action<IServiceCollection> register)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(register);

        var handlers = new ServiceCollection();
        register(handlers);

        foreach (var handler in handlers)
        {
            services.Add(handler);
            if (handler.ImplementationType?.IsDefined(typeof(DurableAttribute), inherit: false) == true)
            {
                services.AddSingleton(new DurableHandler(handler.ServiceType, handler.ImplementationType));
            }
        }

        return services;
    }
}

/// <summary>Hands on the events of a write no command makes, such as a restore from the change
/// journal, which the pipeline's events step never sees.</summary>
/// <remarks>Decision: local ADR 0086 §6</remarks>
public static class WriteOutsideCommand
{
    /// <summary>
    /// Runs <paramref name="write"/> and hands the events of the aggregates it tracked to their
    /// handlers, resolved from a scope of its own, also when it throws: its writes are stored as it
    /// made them. A command it sends that begins no unit of work leaves its events to this. A handler's refusal or exception changes nothing for the caller. Inside a unit of
    /// work the write joins it, and the command's own events step hands the events on.
    /// </summary>
    public static async Task<T> RunAsync<T>(IServiceScopeFactory scopes, Func<Task<T>> write)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(write);

        if (UnitOfWork.Current is not null) return await write().ConfigureAwait(false);

        // Always a set of its own: one already current may be left over from the command that
        // started this flow, whose events step has finished.
        var tracked = HandlerEvents.BeginOwn();
        try
        {
            return await write().ConfigureAwait(false);
        }
        finally
        {
            await HandlerEvents.HandOnCommittedAsync(tracked, scopes).ConfigureAwait(false);
        }
    }
}

/// <summary>Hands each event to its handlers, in order, for the pipeline's events step.</summary>
internal static class DomainEventDispatcher
{
    // Rounds of events raised by commands an event handler sent, before the chain is taken for a loop.
    private const int MaxRounds = 16;

    /// <summary>Runs every in-process handler of each event <paramref name="tracked"/> holds, and queues
    /// each durable one's row; then the events those handlers' own commands raised, until none is left.
    /// The handlers are resolved from a scope of this call's own, which ends before a unit of work runs
    /// what they queued with <see cref="UnitOfWork.AfterCommit"/>.</summary>
    /// <returns>Null, or the first handler's refusal, which stops the rest.</returns>
    /// <exception cref="InvalidOperationException">A durable handler is registered and the host keeps no
    /// outbox, or event handlers keep raising events.</exception>
    public static async Task<Failure?> DispatchAsync(
        TrackedAggregates tracked,
        IServiceScopeFactory scopes,
        CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using var disposing = scope.ConfigureAwait(false);

        var outermost = tracked.BeginHandingOn();
        Failure? refused = null;
        try
        {
            for (var round = 0; refused is null && tracked.DequeueEvents() is { Count: > 0 } events; round++)
            {
                if (round == MaxRounds) throw new InvalidOperationException("Event handlers kept raising events: a loop.");
                refused = await DispatchRoundAsync(events, scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            if (outermost) RunAfterHandedOn(tracked.EndHandingOn());
        }

        return refused;
    }

    /// <summary>Runs what event handlers of a command in no unit of work queued for after its events
    /// (<see cref="UnitOfWork.AfterCommit"/>): every one, the first exception reaching the caller after.</summary>
    private static void RunAfterHandedOn(IReadOnlyList<Action> queued)
    {
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? first = null;
        foreach (var announce in queued)
        {
            try
            {
                announce();
            }
            catch (Exception exception)
            {
                first ??= System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception);
            }
        }

        first?.Throw();
    }

    private static async Task<Failure?> DispatchRoundAsync(
        IReadOnlyList<IDomainEvent> events,
        IServiceProvider services,
        CancellationToken cancellationToken)
    {
        foreach (var domainEvent in events)
        {
            var handlers = services.GetServices(typeof(IDomainEventHandler<>).MakeGenericType(domainEvent.GetType()));
            foreach (var handler in handlers.Cast<IDomainEventHandler>())
            {
                if (handler.GetType().IsDefined(typeof(DurableAttribute), inherit: false))
                {
                    var outbox = services.GetService<IOutboxWriter>() ?? throw new InvalidOperationException(
                        $"{handler.GetType().Name} is durable, so the host needs an outbox.");
                    await outbox.AddAsync(domainEvent, handler.GetType(), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (await handler.Handle(domainEvent, cancellationToken).ConfigureAwait(false) is Failure refused)
                {
                    return refused;
                }
            }
        }

        return null;
    }
}
