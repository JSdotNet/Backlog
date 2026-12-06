using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Abstractions.Goals.Rules;

/// <summary>
/// The rules every iteration window keeps, one per invariant of
/// <c>.devbook/domain/work/domain.invariants.md#iteration</c> (local ADR 0079). An iteration is
/// read, never stored, so the rules sit on <see cref="Iterations"/>, the one function that builds
/// the windows. Each id is the chapter's <c>rule:</c> and the <c>[ProofFact]</c> that proves it.
/// </summary>
public static class IterationRules
{
    /// <summary>An iteration's length is Day, Week, Two weeks or Month.</summary>
    public static readonly Guard<IterationLength> OneOfFourLengths = Rule.Guard<IterationLength>(
        "work.iteration.one-of-four-lengths",
        length => Enum.IsDefined(length),
        length => $"{(int)length} is no iteration length: an iteration is a day, a week, two weeks or a month.");

    /// <summary>A Week window starts on a Monday and ends on the Friday after it, so a
    /// Saturday or a Sunday reads the week after as next.</summary>
    public static readonly Effect WeekRunsMondayToFriday = Rule.Effect("work.iteration.week-runs-monday-to-friday");

    /// <summary>A Two weeks window starts on the two-week start or a whole number of fourteen
    /// days from it; without a start it counts from the Monday of today's week.</summary>
    public static readonly Effect TwoWeeksKeepToTheirStart = Rule.Effect("work.iteration.two-weeks-keep-to-their-start");

    /// <summary>A Month window starts on the first day of a calendar month and ends on its last day.</summary>
    public static readonly Effect MonthIsACalendarMonth = Rule.Effect("work.iteration.month-is-a-calendar-month");

    /// <summary>A step moves to the window of the same length directly before or after, with
    /// none of that length between, so last comes just before next.</summary>
    public static readonly Effect LastComesJustBeforeNext = Rule.Effect("work.iteration.last-comes-just-before-next");
}
