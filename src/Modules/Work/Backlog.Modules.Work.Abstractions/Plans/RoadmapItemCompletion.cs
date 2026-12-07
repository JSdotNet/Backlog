using Backlog.Modules.Work.Abstractions.Plans.DataTransferObjects;

using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Abstractions.Plans;

/// <summary>
/// Whether a roadmap item's work is over, read from the two places that can say so: the
/// tasks it gathered, and — for an item that gathered none — the day a person completed it
/// by hand (<see cref="RoadmapItemDto.CompletedOn"/>).
/// <para>
/// Tasks win. While an item gathers at least one backlog entry, the hand-set day is not
/// read: the item is finished when every entry is done, and ends when the last was ticked
/// off. Devbook chapters are no tasks — a chapter has no status — so an item made only
/// of references is still one a person completes.
/// </para>
/// <para>
/// One rule for every reader — the layout, the keep-up projection, the roadmap's bars and
/// the Insights outlook — and here rather than on the rollup, because the rollup is
/// the task side's answer and the hand-set day is the plan's own.
/// </para>
/// </summary>
public static class RoadmapItemCompletion
{
    /// <summary>
    /// While an item gathers at least one task, its hand-set completion day is kept but not
    /// read: the item is finished when every gathered task is (local ADR 0079). The rule
    /// allows the hand-set day only for an item no task carries.
    /// </summary>
    public static readonly Guard<RoadmapItemRollupDto?> GatheredTasksOutrankACompletionByHand = Rule.Guard<RoadmapItemRollupDto?>(
        "work.plan.gathered-tasks-outrank-a-completion-by-hand",
        rollup => !HasTasks(rollup),
        "Tasks carry this item, so its hand-set completion day is not read.");

    /// <summary>
    /// A devbook chapter registers no progress, so it never carries an item: only a gathered
    /// backlog entry does. The rule allows a gathered link to carry the item unless it is one
    /// of the item's chapters.
    /// </summary>
    public static readonly Guard<(RoadmapItemRollupDto Rollup, RoadmapGatheredLink Link)> ADevbookChapterDoesNotCarryAnItem =
        Rule.Guard<(RoadmapItemRollupDto Rollup, RoadmapGatheredLink Link)>(
            "work.plan.a-devbook-chapter-does-not-carry-an-item",
            gathered => !gathered.Rollup.KnowledgeChapters.Any(chapter => ReferenceEquals(chapter, gathered.Link)),
            gathered => $"{gathered.Link.Key} is a devbook chapter, which registers no progress.");

    /// <summary>Whether tasks carry the item: it gathered at least one backlog entry.
    /// Work that was not read gathered nothing.</summary>
    public static bool HasTasks(RoadmapItemRollupDto? rollup) =>
        rollup is not null
        && rollup.BacklogEntries.Concat(rollup.KnowledgeChapters).Any(link => ADevbookChapterDoesNotCarryAnItem.Check((rollup, link)));

    /// <summary>Whether the item is finished because a person said so: it carries a
    /// completion day and no task outranks it.</summary>
    public static bool IsCompletedByHand(RoadmapItemDto item, RoadmapItemRollupDto? rollup)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.CompletedOn is not null && GatheredTasksOutrankACompletionByHand.Check(rollup);
    }

    /// <summary>Whether the item's work is over: every gathered task is done, or, when it
    /// gathered none, a person completed it.</summary>
    public static bool IsFinished(RoadmapItemDto item, RoadmapItemRollupDto? rollup)
    {
        ArgumentNullException.ThrowIfNull(item);
        return GatheredTasksOutrankACompletionByHand.Check(rollup) ? item.CompletedOn is not null : rollup!.IsFinished;
    }

    /// <summary>When the work ended: the day the last gathered task was ticked off, or the
    /// day a person completed a task-less item. Null while neither says.</summary>
    public static DateOnly? FinishedOn(RoadmapItemDto item, RoadmapItemRollupDto? rollup)
    {
        ArgumentNullException.ThrowIfNull(item);
        return GatheredTasksOutrankACompletionByHand.Check(rollup) ? item.CompletedOn : rollup!.LastCompletedOn;
    }
}
