using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Plans.Services;

namespace Backlog.Modules.Work.Adapters.Sync;

/// <summary>
/// Answers Work's <see cref="IRoadmapCatchUp"/> over the task exchange's
/// <see cref="ITaskFeedTrigger"/>: the roadmap's first read follows a pull when this device is
/// paired and syncing (local ADR 0018, Consequences — the re-projection a load can save would
/// otherwise overwrite an edit the other PC made that morning). The trigger is Sync's and this
/// answer is Work's, so neither sees the other (local ADR 0078 §3, decision Q6).
/// <para>
/// Nothing about the roadmap is decided by the loop. The plan and the pace arrive through
/// the merge like any other document; this only holds the first read back until the
/// cycle carrying them has run, and for no longer than <see cref="Timeout"/>, so a
/// device that is offline or slow draws what it holds rather than a blank roadmap. A head
/// without task replication registers no trigger, and the roadmap reads at once.
/// </para>
/// </summary>
public sealed class RoadmapCatchUp(ITaskFeedTrigger? trigger = null) : IRoadmapCatchUp
{
    /// <summary>
    /// The longest the roadmap's first read waits for a pull.
    /// <para>
    /// A cycle against a reachable service is two requests and takes well under a
    /// second; three is room for a slow one without a person watching a roadmap that
    /// will not draw. A cycle that fails — no network — finishes long before this.
    /// </para>
    /// </summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    /// <inheritdoc />
    public Task CatchUpAsync(CancellationToken cancellationToken = default) =>
        trigger?.CatchUpAsync(Timeout, cancellationToken) ?? Task.CompletedTask;
}
