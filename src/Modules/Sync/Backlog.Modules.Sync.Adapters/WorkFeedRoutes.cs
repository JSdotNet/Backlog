using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.TaskFeed;
using Backlog.Modules.Sync.Abstractions.Services;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// The exchange's half of Work's whole documents on the task feed (local ADR 0085 §11): which
/// <see cref="TaskFeedDocument"/> a kind token names, the mark a document's push is kept under,
/// and what the activity log and the skip lines call it. The mapping of a document to and from
/// what it says is Work's, behind <see cref="ITaskReplication"/>; nothing here looks inside one.
/// </summary>
internal static class WorkFeedRoutes
{
    /// <summary>The roadmap's two documents, in the order the push sends them: first of Work's,
    /// before the GitHub settings' two.</summary>
    public static IReadOnlyList<TaskFeedDocument> Roadmap { get; } = [TaskFeedDocument.Plan, TaskFeedDocument.Pace];

    /// <summary>The documents after the GitHub settings, in the order the push sends them.</summary>
    public static IReadOnlyList<TaskFeedDocument> AfterGitHub { get; } =
    [
        TaskFeedDocument.MyDayPreferences,
        TaskFeedDocument.IterationSettings,
        TaskFeedDocument.Goal,
        TaskFeedDocument.Impediment,
        TaskFeedDocument.StandUpContext,
    ];

    /// <summary>The documents a build learned to take after devices had already pulled past
    /// them, each replayed from the start of the feed once (local ADR 0032, 0035 §9, 0036 §6),
    /// and the token its replay is recorded under.</summary>
    public static IReadOnlyList<(TaskFeedDocument Document, string Kind)> Replayable { get; } =
    [
        (TaskFeedDocument.MyDayPreferences, TaskFeedKinds.MyDayPreferences),
        (TaskFeedDocument.Goal, TaskFeedKinds.Goal),
        (TaskFeedDocument.Impediment, TaskFeedKinds.Impediment),
        (TaskFeedDocument.IterationSettings, TaskFeedKinds.IterationSettings),
    ];

    /// <summary>The Work document a kind token names, or null for any other kind. Ordinal, as
    /// every token on the feed is compared; the plan answers to the token it carried before
    /// local ADR 0085 §4 as well as its own.</summary>
    public static TaskFeedDocument? KindOf(string? type) => type switch
    {
        TaskFeedKinds.Plan or TaskFeedKinds.LegacyPlan => TaskFeedDocument.Plan,
        TaskFeedKinds.PlanningPace => TaskFeedDocument.Pace,
        TaskFeedKinds.MyDayPreferences => TaskFeedDocument.MyDayPreferences,
        TaskFeedKinds.IterationSettings => TaskFeedDocument.IterationSettings,
        TaskFeedKinds.Goal => TaskFeedDocument.Goal,
        TaskFeedKinds.Impediment => TaskFeedDocument.Impediment,
        TaskFeedKinds.StandUpContext => TaskFeedDocument.StandUpContext,
        _ => null,
    };

    /// <summary>Whether a document is an impediment edit the phone asked for.</summary>
    public static bool IsImpedimentEdit(TaskChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return string.Equals(change.Task.Type, TaskFeedKinds.ImpedimentEdit, StringComparison.Ordinal);
    }

    /// <summary>The key a document's push mark is kept under in
    /// <see cref="TaskSyncState.DocumentWatermarks"/>: one per goal and per impediment, prefixed
    /// by the kind token so it never meets another kind's marks; the kind token itself for a
    /// document a head holds one of.</summary>
    public static string MarkOf(TaskFeedDocument document, TaskChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return document switch
        {
            TaskFeedDocument.Goal => $"{TaskFeedKinds.Goal}/{change.Id:D}",
            TaskFeedDocument.Impediment => $"{TaskFeedKinds.Impediment}/{change.Id:D}",
            _ => change.Task.Type,
        };
    }

    /// <summary>What the activity log files a document under.</summary>
    public static SyncItemKind ItemKindOf(TaskFeedDocument document) => document switch
    {
        TaskFeedDocument.Plan or TaskFeedDocument.Pace => SyncItemKind.Roadmap,
        TaskFeedDocument.MyDayPreferences => SyncItemKind.MyDayPreferences,
        TaskFeedDocument.IterationSettings => SyncItemKind.IterationSettings,
        TaskFeedDocument.Goal or TaskFeedDocument.StandUpContext => SyncItemKind.Goal,
        TaskFeedDocument.Impediment => SyncItemKind.Impediment,
    };

    /// <summary>What a document should have read as, for the line that says it did not.</summary>
    public static string ReadsAs(TaskFeedDocument document) => document switch
    {
        TaskFeedDocument.Plan or TaskFeedDocument.Pace => "that document",
        TaskFeedDocument.MyDayPreferences => "the My Day preferences",
        TaskFeedDocument.IterationSettings => "the iteration settings",
        TaskFeedDocument.Goal => "that goal",
        TaskFeedDocument.Impediment => "that impediment",
        TaskFeedDocument.StandUpContext => "the stand-up context",
    };
}
