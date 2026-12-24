using Backlog.Modules.Events.Contracts.Services;
using Backlog.Modules.Events.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events.Services;

/// <summary>
/// The one place a change to an event or a series is announced: raised after the commit by
/// <see cref="AnnounceKnowledgeEventChange"/> for every command that saved one — a pane edit, the To Event
/// route, the Harvest Task Policy, an applied attachment request, an agent's tool. An open pane hears it as
/// <see cref="IKnowledgeEventChangeNotice"/>, and <see cref="KnowledgeEventReplication"/> forwards it as
/// <see cref="IKnowledgeEventReplication.Changed"/>, so the sync loop pushes the change within seconds
/// instead of on its next tick. A copy taken from another device is never announced.
/// </summary>
/// <remarks>A singleton, because the listeners and the writers are rarely in the same scope: the pane
/// subscribes from its window's, the policy writes from its worker's, and the sync loop reads from the root
/// provider.</remarks>
public sealed class KnowledgeEventChangeNotice : IKnowledgeEventChangeNotice
{
    public event Action? Changed;

    /// <summary>Tells the listeners once the current unit of work commits; at once outside one.</summary>
    public void Raise() => UnitOfWork.AfterCommit(() => Changed?.Invoke());

    /// <summary>Raises the notice for the command running now, unless an event handler already did for it:
    /// one command saving an event and its series, or one event twice, is one change.</summary>
    internal Task<Result> RaiseOncePerCommand()
    {
        if (TrackedAggregates.Current?.FirstFor(this) ?? true) Raise();
        return Task.FromResult(Result.Success());
    }
}

/// <summary>An event a command changed is announced: <see cref="KnowledgeEventChanged"/> raises the
/// <see cref="KnowledgeEventChangeNotice"/> after the commit, once per command however many events or series
/// it saved (<see cref="KnowledgeEventChangeNotice.RaiseOncePerCommand"/>). Transient, as the notice it raises
/// is a singleton: the sync loop resolves from the root provider.</summary>
internal sealed class AnnounceKnowledgeEventChange(KnowledgeEventChangeNotice notice) : IDomainEventHandler<KnowledgeEventChanged>
{
    public Task<Result> Handle(KnowledgeEventChanged domainEvent, CancellationToken cancellationToken) => notice.RaiseOncePerCommand();
}

/// <summary>A series a command changed is announced, as <see cref="AnnounceKnowledgeEventChange"/> announces an
/// event: the one notice, once per command.</summary>
internal sealed class AnnounceEventSeriesChange(KnowledgeEventChangeNotice notice) : IDomainEventHandler<EventSeriesChanged>
{
    public Task<Result> Handle(EventSeriesChanged domainEvent, CancellationToken cancellationToken) => notice.RaiseOncePerCommand();
}
