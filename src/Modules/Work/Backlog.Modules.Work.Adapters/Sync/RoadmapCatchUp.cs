using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Plans.Services;

namespace Backlog.Modules.Work.Adapters.Sync;

/// <summary>
/// Answers Work's <see cref="IRoadmapCatchUp"/> over the task exchange's
/// <see cref="ITaskFeedTrigger"/>: the roadmap's first read waits for a pull while this device is
/// paired and syncing, for at most <see cref="Timeout"/>, so a re-projection never overwrites an
/// edit another device made. Without a trigger the roadmap reads at once.
/// </summary>
/// <remarks>Decision: local ADR 0018 (Consequences); local ADR 0078 §3.</remarks>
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
