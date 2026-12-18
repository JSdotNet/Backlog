using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// The kind tokens of documents this build does not keep but may still find on the task
/// feed: a replica holds what older builds pushed, and nothing deletes it there.
/// <para>
/// A desktop reads such a document and drops it: counted as nothing to do, never written,
/// and never mistaken for a task. The phone's <c>TaskFold</c> skips the same tokens.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0035 §1</remarks>
public static class RetiredReplicaDocuments
{
    /// <summary>The kind token a retired sprint series document carries.</summary>
    public const string SprintSeriesType = TaskFeedKinds.SprintSeries;

    /// <summary>Whether a document is one of the retired kinds. Ordinal, as every token on
    /// the feed is compared.</summary>
    public static bool IsRetired(TaskChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return string.Equals(change.Task.Type, SprintSeriesType, StringComparison.Ordinal);
    }
}
