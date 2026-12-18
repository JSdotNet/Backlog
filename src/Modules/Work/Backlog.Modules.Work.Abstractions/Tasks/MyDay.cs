namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>
/// Whether a task is in the reader's My Day — the one rule the desktop and the phone
/// both read (local ADR 0032, §5; <c>.devbook/domain/work/domain.md#my-day</c>).
/// <para>
/// Read time only: the switch never writes a stamp. Pure and clock-free, so the two heads
/// agree whenever they agree on the date.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/work/context.md#clear-my-day-overnight</remarks>
public static class MyDay
{
    /// <summary>Whether a task stamped <paramref name="stamp"/>, finished on
    /// <paramref name="completedOn"/> (<c>null</c> while unfinished), is in the My Day
    /// of <paramref name="today"/>.</summary>
    /// <param name="clearsOvernight">The person's Clear My Day overnight switch; on
    /// is the default and today's rule.</param>
    public static bool Includes(DateOnly? stamp, DateOnly? completedOn, DateOnly today, bool clearsOvernight)
    {
        if (stamp is not { } day) return false;
        if (day == today) return true;
        if (day > today || clearsOvernight) return false;

        // Carried over: in while unfinished, and ticked on the day it was finished.
        return completedOn is null || completedOn == today;
    }

    /// <summary>
    /// Whether the task was planned for <paramref name="today"/> itself — the stamp is
    /// today, not carried from an earlier day. An agenda slot belongs to the stamp's
    /// day (<c>.devbook/domain/work/domain.task.md#agenda-time</c>), so only such a task
    /// shows one; a carried task is in My Day without a slot.
    /// </summary>
    public static bool IsPlannedFor(DateOnly? stamp, DateOnly today) => stamp == today;
}
