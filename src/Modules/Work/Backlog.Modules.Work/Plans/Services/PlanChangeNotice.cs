using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Plans.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Plans.Services;

/// <summary>
/// The notice every plan screen re-reads on, raised after the commit: by <see cref="AnnouncePlanChange"/>
/// for a plan a command changed, and by <see cref="RoadmapReplication"/> for a copy pulled from another
/// device. The screens and the joins hear it as <see cref="IPlanChangeNotice"/>. It carries nothing;
/// nothing that must happen hangs on it.
/// </summary>
/// <remarks>A singleton, because the listener and the writer are rarely in the same scope: the band
/// subscribes from its screen's, and the Tasks pane's Import writes through a join resolved in its own.</remarks>
public sealed class PlanChangeNotice : IPlanChangeNotice
{
    public event Action? Changed;

    /// <summary>Tells the screens once the current unit of work commits; at once outside one.</summary>
    public void Raise() => UnitOfWork.AfterCommit(() => Changed?.Invoke());
}

/// <summary>A plan a command changed is shown again: <see cref="PlanChanged"/> raises the
/// <see cref="PlanChangeNotice"/> after the commit, once per command.</summary>
internal sealed class AnnouncePlanChange(PlanChangeNotice notice) : IDomainEventHandler<PlanChanged>
{
    public Task<Result> Handle(PlanChanged domainEvent, CancellationToken cancellationToken)
    {
        if (TrackedAggregates.Current?.FirstFor(notice) ?? true) notice.Raise();
        return Task.FromResult(Result.Success());
    }
}

/// <summary>A plan a person, an import, the keep-up projection or an alias move changed here reaches
/// the sync loop after the commit, once per command, and the loop pushes it. A pulled copy raises no
/// <see cref="PlanChanged"/>, so it is never pushed back.</summary>
internal sealed class ForwardPlanChangeToSync(RoadmapReplication replication) : IDomainEventHandler<PlanChanged>
{
    public Task<Result> Handle(PlanChanged domainEvent, CancellationToken cancellationToken)
    {
        if (TrackedAggregates.Current?.FirstFor(replication) ?? true) UnitOfWork.AfterCommit(replication.ForwardLocalChange);
        return Task.FromResult(Result.Success());
    }
}
