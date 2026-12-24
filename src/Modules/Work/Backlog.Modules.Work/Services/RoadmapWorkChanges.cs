using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Services;

/// <summary>
/// Answers the plan side's <see cref="IRoadmapWorkChanges"/> with every local task write,
/// which <see cref="AnnounceRoadmapWorkChange"/> hands it. Plan writes, the plan items
/// an import lays out included, are the plan side's own to announce and already are.
/// <para>
/// A copy the sync pull applies raises no event, so another machine's edits are not heard
/// here either; the band still reads them on its next load.
/// </para>
/// </summary>
public sealed class RoadmapWorkChanges : IRoadmapWorkChanges
{
    public event Action? Changed;

    /// <summary>Tells the listeners the roadmap may read differently now.</summary>
    public void Raise() => UnitOfWork.AfterCommit(() => Changed?.Invoke());
}

/// <summary>A task a command changed may move what the roadmap gathers from it.</summary>
internal sealed class AnnounceRoadmapWorkChange(RoadmapWorkChanges changes) : TaskChangeReaction(changes, changes.Raise);
