using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Tasks.DomainModels;

namespace Backlog.Modules.Work.Tasks.Services;

/// <summary>Produces the next occurrence of a repeating entry.</summary>
/// <remarks>Term: .devbook/domain/work/domain.md#occurrence-spawning</remarks>
internal static class RecurrencePolicy
{
    /// <summary>
    /// The successor of a completed occurrence, with the id
    /// <see cref="OccurrenceSpawning.SuccessorId"/> gives it and a creation time read from
    /// <paramref name="clock"/>, the system's when null. Throws when
    /// <paramref name="completed"/> carries no recurrence.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/domain.invariants.md#invariant-the-next-occurrence-carries-the-repeat-and-starts-fresh</remarks>
    public static TaskItem NextOccurrence(TaskItem completed, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(completed);
        if (completed.Recurrence is null)
            throw new InvalidOperationException("Only an entry that carries a recurrence has a next occurrence.");

        var successor = new TaskItem(
            OccurrenceSpawning.SuccessorId(completed.Id),
            completed.Title,
            completed.ContentMd,
            completed.Type,
            EntryStatus.Ready,
            completed.Priority,
            completed.RepoIds,
            completed.Tags,
            sourceInboxId: null,
            createdAt: (clock ?? TimeProvider.System).GetUtcNow(),
            recurrenceSourceId: completed.Id);

        successor.SetArea(completed.Area);
        successor.SetRecurrence(completed.Recurrence);
        successor.SetDependsOn(completed.DependsOn);
        successor.SetDevbookReferences(completed.DevbookReferences);
        successor.SetDueOn(NextDueOn(completed.DueOn, completed.Recurrence));

        // The rank comes across so the next occurrence lands where the person put
        // the last one. Sharing a rank with the entry it followed is fine: equal
        // ranks fall back to recency, which puts the live occurrence above the
        // finished one.
        successor.SetOrder(completed.Order);

        // Sub-items come across as the steps of the repeat, not as the state of
        // the occurrence — a checklist finished last week is the checklist to do
        // again, so AddSubItem's default pending status is exactly right and
        // nothing here copies the done flags.
        foreach (var subItem in completed.SubItems.OrderBy(item => item.Order))
        {
            successor.AddSubItem(subItem.Title, subItem.Notes);
        }

        return successor;
    }

    /// <summary>
    /// The date the repeat next falls due after <paramref name="anchor"/>, the completed
    /// occurrence's own due date; null when it has none, never today instead.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/domain.md#occurrence-spawning</remarks>
    public static DateOnly? NextDueOn(DateOnly? anchor, Recurrence recurrence)
    {
        ArgumentNullException.ThrowIfNull(recurrence);
        if (anchor is not { } from) return null;

        // A weekday-restricted repeat answers "which of these days comes next",
        // and the interval has nothing to add to that: the grammar cannot express
        // an interval and a weekday set at once, and if one ever reaches here the
        // set is the more specific statement of the two.
        if (recurrence.Weekdays is { Count: > 0 } weekdays)
        {
            var allowed = weekdays.Distinct().ToHashSet();
            var candidate = from.AddDays(1);
            for (var step = 0; step < 7; step++, candidate = candidate.AddDays(1))
            {
                if (allowed.Contains(candidate.DayOfWeek)) return candidate;
            }

            return from.AddDays(1);
        }

        var interval = Math.Max(recurrence.Interval, 1);

        // AddMonths and AddYears clamp to the end of the shorter month, so the
        // 31st repeating monthly lands on the 28th in February and stays a date
        // that exists. Clamping is what the BCL does and what a calendar app does;
        // the alternative is throwing at the end of January.
        return recurrence.Unit switch
        {
            RecurrenceUnit.Day => from.AddDays(interval),
            RecurrenceUnit.Week => from.AddDays(7 * interval),
            RecurrenceUnit.Month => from.AddMonths(interval),
            RecurrenceUnit.Year => from.AddYears(interval),
            _ => from.AddDays(interval)
        };
    }
}
