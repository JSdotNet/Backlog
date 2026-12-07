using Backlog.Modules.Work.Abstractions.Tasks;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Tasks.DomainModels.Rules;

/// <summary>
/// The rules the <see cref="TaskItem"/> enforces, one per invariant of
/// <c>.devbook/domain/work/domain.task.invariants.md</c> that the aggregate holds (local ADR 0079).
/// Each id is the chapter's <c>rule:</c> and the <c>[ProofFact]</c> that proves it; the rules the
/// task's value objects, its text save and the dependency chain hold are declared on those types.
/// </summary>
public static class TaskRules
{
    /// <summary>A status change moves only along the Task lifecycle.</summary>
    public static readonly Guard<(EntryStatus From, EntryStatus To)> StatusLifecycle =
        Rule.Guard<(EntryStatus From, EntryStatus To)>(
            "work.task.status-lifecycle",
            move => EntryStatusFlow.IsAllowed(move.From, move.To),
            move => $"A task cannot move from {move.From} to {move.To}.");

    /// <summary>The first move into progress stamps <c>started_on</c>, and a date already held stays.</summary>
    public static readonly Effect FirstInProgressStampsStart = Rule.Effect("work.task.first-in-progress-stamps-start");

    /// <summary>Every edit moves <c>updated_at</c> later than it was, even past a stamp from a clock that runs ahead.</summary>
    public static readonly Effect EveryEditRestamps = Rule.Effect("work.task.every-edit-restamps");

    /// <summary>Restoring a deleted task stamps it after its tombstone.</summary>
    public static readonly Effect RestoreStampsAfterTombstone = Rule.Effect("work.task.restore-stamps-after-tombstone");

    /// <summary>A task outside My Day holds no agenda time: one given to it is dropped.</summary>
    public static readonly Effect AgendaTimeNeedsMyDay = Rule.Effect("work.task.agenda-time-needs-my-day");

    /// <summary>Changing or clearing the My Day date drops the agenda time; the same date keeps it.</summary>
    public static readonly Effect NewMyDayDropsAgendaTime = Rule.Effect("work.task.new-my-day-drops-agenda-time");

    /// <summary>A sub-item changes only through its task: the task applies every change to one.</summary>
    public static readonly Effect SubItemsChangeThroughTask = Rule.Effect("work.task.sub-items-change-through-task");

    /// <summary>Progress is the share of done sub-items, and zero when there are none: a task with sub-items has a share.</summary>
    public static readonly Guard<int> ProgressFollowsSubItems = Rule.Guard<int>(
        "work.task.progress-follows-sub-items",
        count => count > 0,
        "A task with no sub-items has no share of them done.");

    /// <summary>A projection reference is added only through the task.</summary>
    public static readonly Effect ProjectionRefsChangeThroughTask = Rule.Effect("work.task.projection-refs-change-through-task");

    /// <summary>A usage event is recorded only through the task.</summary>
    public static readonly Effect UsageEventsChangeThroughTask = Rule.Effect("work.task.usage-events-change-through-task");

    /// <summary>A task holds one planned-hours figure a day, the last one given winning, in date order.</summary>
    public static readonly Effect OnePlannedHoursFigureADay = Rule.Effect("work.task.one-planned-hours-figure-a-day");

    /// <summary>
    /// Unlinking removes every reference to the named artifact and no other: a held reference
    /// stays unless its target type, external id and — unless any repository will do — its
    /// repository all match the named one, compared without regard to case.
    /// </summary>
    public static readonly Guard<(ProjectionRef Held, ProjectionRef Named, bool AnyRepository)> UnlinkRemovesTheNamedArtifact =
        Rule.Guard<(ProjectionRef Held, ProjectionRef Named, bool AnyRepository)>(
            "work.task.unlink-removes-the-named-artifact",
            link => !IsTheNamedArtifact(link.Held, link.Named, link.AnyRepository),
            link => $"{link.Held.TargetType} {link.Held.ExternalId} in {link.Held.RepoId} is the artifact named.");

    /// <summary>Unlinking what the task does not hold changes nothing: only an unlink that removed something restamps.</summary>
    public static readonly Guard<int> UnlinkOfNothingChangesNothing = Rule.Guard<int>(
        "work.task.unlink-of-nothing-changes-nothing",
        removed => removed > 0,
        "Nothing was unlinked, so nothing changed.");

    /// <summary>Effort is absent or zero or more; a negative estimate is refused.</summary>
    public static readonly Guard<int?> EffortIsNeverNegative = Rule.Guard<int?>(
        "work.task.effort-is-never-negative",
        effort => effort is null or >= 0,
        effort => $"An effort of {effort} is negative; an estimate is zero or more.");

    /// <summary>A blank area is stored as no area, and any other area trimmed.</summary>
    public static readonly Effect BlankAreaIsUnfiled = Rule.Effect("work.task.blank-area-is-unfiled");

    /// <summary>A plan id is kept as written, sigil included: trimmed, a blank stored as none, the sigil never lifted.</summary>
    public static readonly Effect PlanIdKeepsItsSigil = Rule.Effect("work.task.plan-id-keeps-its-sigil");

    private static bool IsTheNamedArtifact(ProjectionRef held, ProjectionRef named, bool anyRepository) =>
        string.Equals(held.TargetType, named.TargetType, StringComparison.OrdinalIgnoreCase)
        && string.Equals((held.ExternalId ?? string.Empty).Trim(), (named.ExternalId ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase)
        && (anyRepository || string.Equals(held.RepoId, named.RepoId, StringComparison.OrdinalIgnoreCase));
}
