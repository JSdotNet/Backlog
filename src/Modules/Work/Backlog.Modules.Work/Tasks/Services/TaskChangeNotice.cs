using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.SharedKernel.Handlers;

using JSdotNet.Domain.Entities;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>
/// The notice every reader of tasks re-reads on, raised after the commit by <see cref="AnnounceTaskChange"/>
/// for a task changed on this machine. The readers hear it as <see cref="ITaskChangeNotice"/>. It
/// carries nothing; nothing that must happen hangs on it.
/// </summary>
/// <remarks>A singleton, because the listener and the writer are rarely in the same scope: a pane
/// subscribes from its window's, and the MCP server writes from a request's.</remarks>
public sealed class TaskChangeNotice : ITaskChangeNotice
{
    public event Action? Changed;

    /// <summary>Tells the listeners once the current unit of work commits; at once outside one.</summary>
    public void Raise() => UnitOfWork.AfterCommit(() => Changed?.Invoke());
}

/// <summary>Where the sync loop hears that a task changed on this machine: <see cref="ForwardTaskChangeToSync"/>
/// forwards to it, and <c>TaskReplication</c>, which is transient, passes its event through.</summary>
public sealed class LocalTaskChanges
{
    public event Action? Changed;

    /// <summary>Tells the sync loop a task was written here.</summary>
    public void Forward() => Changed?.Invoke();
}

/// <summary>
/// A reaction to any change of a task, run after the commit and once per command however many
/// tasks it changed. Registered with <see cref="TaskChangeReactions.AddTaskChangeReaction{T}"/>.
/// </summary>
/// <param name="reaction">What reacts: the singleton that makes the reaction one per command.</param>
/// <param name="react">What to run.</param>
internal abstract class TaskChangeReaction(object reaction, Action react)
    : IDomainEventHandler<TaskChanged>, IDomainEventHandler<TaskStatusChanged>
{
    public Task<Result> Handle(TaskChanged domainEvent, CancellationToken cancellationToken) => ReactAsync();

    public Task<Result> Handle(TaskStatusChanged domainEvent, CancellationToken cancellationToken) => ReactAsync();

    Task<Result> IDomainEventHandler.Handle(IDomainEvent domainEvent, CancellationToken cancellationToken) => ReactAsync();

    private Task<Result> ReactAsync()
    {
        if (TrackedAggregates.Current?.FirstFor(reaction) ?? true) UnitOfWork.AfterCommit(react);
        return Task.FromResult(Result.Success());
    }
}

internal static class TaskChangeReactions
{
    /// <summary>Registers <typeparamref name="T"/> for both events a task raises.</summary>
    /// <remarks>Transient, over singletons only: a Notifications command, sent from the root provider,
    /// can save a task (an answer's follow-up), and its events step then resolves these there.</remarks>
    public static IServiceCollection AddTaskChangeReaction<T>(this IServiceCollection handlers)
        where T : TaskChangeReaction =>
        handlers
            .AddTransient<IDomainEventHandler<TaskChanged>, T>()
            .AddTransient<IDomainEventHandler<TaskStatusChanged>, T>();
}

/// <summary>A task a command changed is shown again.</summary>
internal sealed class AnnounceTaskChange(TaskChangeNotice notice) : TaskChangeReaction(notice, notice.Raise);

/// <summary>A task changed here reaches the sync loop, which pushes every task changed since its
/// saved watermark. A pulled copy raises no event, so it is never pushed back.</summary>
/// <remarks>Not durable: the watermark already keeps a change this misses (local ADR 0086 §6).</remarks>
internal sealed class ForwardTaskChangeToSync(LocalTaskChanges changes) : TaskChangeReaction(changes, changes.Forward);
