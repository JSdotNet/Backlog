using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>
/// The notice every goal screen re-reads on, raised after the commit: by <see cref="AnnounceGoalChange"/>
/// for a goal a command changed, and by <see cref="GoalReplication"/> for a copy pulled from another
/// device. The screens hear it as <see cref="IGoalChangeNotice"/>. It names no goal and carries
/// nothing; nothing that must happen hangs on it. A singleton, because the commands run in scopes of
/// their own.
/// </summary>
public sealed class GoalChangeNotice : IGoalChangeNotice
{
    public event Action? Changed;

    /// <summary>Tells the screens once the current unit of work commits; at once outside one.</summary>
    public void Raise() => UnitOfWork.AfterCommit(() => Changed?.Invoke());
}

/// <summary>A goal a command changed is shown again: <see cref="GoalChanged"/> raises the
/// <see cref="GoalChangeNotice"/> after the commit, once per command however many goals it changed.</summary>
internal sealed class AnnounceGoalChange(GoalChangeNotice notice) : IDomainEventHandler<GoalChanged>
{
    public Task<Result> Handle(GoalChanged domainEvent, CancellationToken cancellationToken)
    {
        if (TrackedAggregates.Current?.FirstFor(notice) ?? true) notice.Raise();
        return Task.FromResult(Result.Success());
    }
}

/// <summary>A goal a person or an agent changed here reaches the sync loop after the commit, once per
/// command, and the loop pushes every goal that changed. A pulled copy raises no
/// <see cref="GoalChanged"/>, so it is never pushed back.</summary>
internal sealed class ForwardGoalChangeToSync(GoalReplication replication) : IDomainEventHandler<GoalChanged>
{
    public Task<Result> Handle(GoalChanged domainEvent, CancellationToken cancellationToken)
    {
        if (TrackedAggregates.Current?.FirstFor(replication) ?? true) UnitOfWork.AfterCommit(replication.ForwardLocalChange);
        return Task.FromResult(Result.Success());
    }
}
