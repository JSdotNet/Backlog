using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;

namespace Backlog.Modules.Work.Adapters.Sync;

/// <summary>
/// How a goal is written on the task feed: a whole document under the goal's own id with
/// the kind token <c>goal</c> (local ADR 0035 §9), on the terms the roadmap's plan travels
/// on (local ADR 0018). Work's mapping half (local ADR 0078): the exchange routes the
/// document by <see cref="TaskFeedKinds.Goal"/> and keeps its push mark; what a goal says, and
/// which copy wins, is Work's, behind <see cref="IGoalReplication"/> (local ADR 0075 §5).
/// <para>
/// The kind token is <see cref="TaskFeedKinds"/>'; the phone's <c>TaskFold</c> skips the same
/// token. It is persisted on every replica, so it is never renamed.
/// </para>
/// </summary>
public static class GoalReplicaDocuments
{
    /// <summary>The kind token a goal document carries.</summary>
    public const string GoalType = TaskFeedKinds.Goal;

    /// <summary>What the activity log calls a goal whose title this build could not read.</summary>
    public const string UntitledTitle = "Goal";

    private static readonly WholeDocumentKind Kind = new(GoalType, UntitledTitle);

    /// <summary>Whether a document is a goal's. Ordinal, as every token on the feed is compared.</summary>
    public static bool IsGoal(TaskChange change) => Kind.Is(change);

    /// <summary>The key a goal's push mark is kept under in
    /// <see cref="TaskSyncState.DocumentWatermarks"/>: one per goal, prefixed by the kind
    /// token so it never meets another kind's marks.</summary>
    public static string MarkOf(Guid goalId) => Kind.MarkOf(goalId);

    /// <summary>The goal as a task-shaped change, titled by the goal's title.</summary>
    public static TaskChange ToChange(GoalReplicaCopyDto copy)
    {
        ArgumentNullException.ThrowIfNull(copy);

        return Kind.ToChange(copy.Id, copy.Title, copy.Content, copy.UpdatedAt);
    }

    /// <summary>The copy a pulled document carries, as Work takes it.</summary>
    public static GoalReplicaCopyDto ToCopy(TaskChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return new GoalReplicaCopyDto(
            change.Id, WholeDocumentKind.TitleOf(change), WholeDocumentKind.ContentOf(change), change.UpdatedAt);
    }
}
