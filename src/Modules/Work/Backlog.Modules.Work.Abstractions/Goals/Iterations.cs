using System.Runtime.CompilerServices;
using Backlog.Modules.Work.Abstractions.Goals.Rules;
using Backlog.SharedKernel;
using JSdotNet.Domain.Results;

namespace Backlog.Modules.Work.Abstractions.Goals;

/// <summary>
/// One window over the calendar (<c>.devbook/domain/work/domain.md#iteration</c>): its
/// length and its first and last day, both included. Nobody creates or closes one; it is
/// read from today on every reading. Equality is by length and first day, the last day
/// following from both.
/// </summary>
public readonly record struct IterationWindow(IterationLength Length, DateOnly First, DateOnly Last)
{
    public bool Contains(DateOnly day) => day >= First && day <= Last;
}

/// <summary>
/// Builds the iteration windows: <see cref="Current"/> is the window the reading calls
/// <b>next</b> — the one holding today, or the first after today when today falls in none —
/// and <see cref="Previous"/> of it is <b>last</b>. Pure, and in the module's published
/// surface so every head reads the same windows.
/// <list type="bullet">
/// <item>Day: one worked day of the person's working week; stepping skips the days not worked.
/// A week with no worked day at all reads as Monday to Friday, so a step always ends.</item>
/// <item>Week: Monday to Friday.</item>
/// <item>Two weeks: fourteen days from the two-week start, or a whole number of fourteen days
/// before or after it; without a start, from the Monday of today's week.</item>
/// <item>Month: one calendar month.</item>
/// </list>
/// Each of those shapes but Day's, the four lengths and the step between windows is a named
/// rule of <see cref="IterationRules"/> (local ADR 0079).
/// </summary>
public static class Iterations
{
    /// <summary>How far a Day step looks for a worked date: further than the longest
    /// run of days off a person can block, with a week either side.</summary>
    private const int DaySearchLimit = WorkingHours.MaxDaysOffRange + 14;

    /// <summary>The window holding <paramref name="today"/>, or the first after it.</summary>
    public static IterationWindow Current(DateOnly today, IterationLength length, DateOnly? twoWeekStart, WorkingHours week)
    {
        ArgumentNullException.ThrowIfNull(week);
        OneOfFourLengths(length);

        return length switch
        {
            IterationLength.Day => DayOf(today, week),
            IterationLength.Week => WeekOf(today),
            IterationLength.TwoWeeks => TwoWeeksOf(today, twoWeekStart),
            _ => MonthOf(today),
        };
    }

    /// <summary>The worked day holding <paramref name="today"/>, or the first after it.</summary>
    private static IterationWindow DayOf(DateOnly today, WorkingHours week)
    {
        var day = Worked(today, Usable(week), forward: true);
        return new IterationWindow(IterationLength.Day, day, day);
    }

    /// <summary>The calendar week holding <paramref name="today"/>, cut to Monday to Friday by
    /// <see cref="IterationRules.WeekRunsMondayToFriday"/>; a weekend day reads the week after.</summary>
    private static IterationWindow WeekOf(DateOnly today)
    {
        var monday = CalendarWeek.MondayOf(today);
        var window = new StrongBox<IterationWindow>(new IterationWindow(IterationLength.Week, monday, monday.AddDays(6)));
        IterationRules.WeekRunsMondayToFriday.Apply(window, today, static (held, day) =>
        {
            var first = day > held.Value.First.AddDays(4) ? held.Value.First.AddDays(7) : held.Value.First;
            held.Value = held.Value with { First = first, Last = first.AddDays(4) };
        });
        return window.Value;
    }

    /// <summary>The fourteen days from the Monday of today's week, moved onto the two-week
    /// start's fortnights by <see cref="IterationRules.TwoWeeksKeepToTheirStart"/>; without a
    /// start that Monday is the start.</summary>
    private static IterationWindow TwoWeeksOf(DateOnly today, DateOnly? twoWeekStart)
    {
        var monday = CalendarWeek.MondayOf(today);
        var window = new StrongBox<IterationWindow>(new IterationWindow(IterationLength.TwoWeeks, monday, monday.AddDays(13)));
        IterationRules.TwoWeeksKeepToTheirStart.Apply(window, (Today: today, Start: twoWeekStart ?? monday), static (held, from) =>
        {
            var offset = from.Today.DayNumber - from.Start.DayNumber;
            var first = from.Start.AddDays((int)Math.Floor(offset / 14d) * 14);
            held.Value = held.Value with { First = first, Last = first.AddDays(13) };
        });
        return window.Value;
    }

    /// <summary>The month from <paramref name="today"/>, laid on the calendar month holding it
    /// by <see cref="IterationRules.MonthIsACalendarMonth"/>.</summary>
    private static IterationWindow MonthOf(DateOnly today)
    {
        var window = new StrongBox<IterationWindow>(new IterationWindow(IterationLength.Month, today, today.AddMonths(1).AddDays(-1)));
        IterationRules.MonthIsACalendarMonth.Apply(window, today, static (held, day) =>
        {
            var first = new DateOnly(day.Year, day.Month, 1);
            held.Value = held.Value with { First = first, Last = first.AddMonths(1).AddDays(-1) };
        });
        return window.Value;
    }

    /// <summary>Refuses a length that is none of the four (<see cref="IterationRules.OneOfFourLengths"/>):
    /// an undefined enum value is a caller's bug, so it is an argument exception, not a result.</summary>
    private static void OneOfFourLengths(IterationLength length)
    {
        var verdict = IterationRules.OneOfFourLengths.Enforce(length);
        if (verdict is Error error)
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, error.ToString());
        }

        if (verdict is Failure { Error: var firstError })
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, firstError.ToString());
        }
    }

    /// <summary>The window just before <paramref name="window"/>.</summary>
    public static IterationWindow Previous(IterationWindow window, WorkingHours week) => Step(window, week, forward: false);

    /// <summary>The window just after <paramref name="window"/>.</summary>
    public static IterationWindow Following(IterationWindow window, WorkingHours week) => Step(window, week, forward: true);

    /// <summary>The <paramref name="count"/> windows ending with <paramref name="last"/>,
    /// oldest first — the history a forecast reads its done rate from.</summary>
    public static IReadOnlyList<IterationWindow> History(IterationWindow last, int count, WorkingHours week)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        var windows = new List<IterationWindow> { last };
        while (windows.Count < count) windows.Insert(0, Previous(windows[0], week));
        return windows;
    }

    /// <summary>How many dates of <paramref name="window"/> the working week works.</summary>
    public static int WorkedDays(IterationWindow window, WorkingHours week) => WorkedDays(window.First, window.Last, week);

    /// <summary>How many dates from <paramref name="from"/> through <paramref name="through"/>,
    /// both included, the working week works; 0 when <paramref name="through"/> is before
    /// <paramref name="from"/>.</summary>
    public static int WorkedDays(DateOnly from, DateOnly through, WorkingHours week)
    {
        ArgumentNullException.ThrowIfNull(week);

        var usable = Usable(week);
        var count = 0;
        for (var day = from; day <= through; day = day.AddDays(1))
        {
            if (usable.IsWorked(day)) count++;
        }

        return count;
    }

    /// <summary>
    /// A pace in points a week scaled to <paramref name="window"/>
    /// (<c>.devbook/domain/work/domain.md#pace</c>): the pace times the window's worked
    /// days, divided by the worked weekdays of the week's pattern, rounded to whole points
    /// with halves away from zero. 18 a week reads 18 for a Week and 4 for a Day.
    /// </summary>
    public static int Capacity(decimal pointsPerWeek, IterationWindow window, WorkingHours week)
    {
        ArgumentNullException.ThrowIfNull(week);

        var usable = Usable(week);
        var perWeek = WorkingHours.Week.Count(usable.IsWorked);
        return (int)Math.Round(pointsPerWeek * WorkedDays(window, usable) / perWeek, MidpointRounding.AwayFromZero);
    }

    private static IterationWindow Step(IterationWindow window, WorkingHours week, bool forward)
    {
        ArgumentNullException.ThrowIfNull(week);
        OneOfFourLengths(window.Length);

        var stepped = new StrongBox<IterationWindow>(window);
        IterationRules.LastComesJustBeforeNext.Apply(stepped, (Week: week, Forward: forward), static (held, step) =>
            held.Value = Adjacent(held.Value, step.Week, step.Forward));
        return stepped.Value;
    }

    /// <summary>The window of the same length directly after <paramref name="window"/>, or
    /// directly before it, with none of that length between.</summary>
    private static IterationWindow Adjacent(IterationWindow window, WorkingHours week, bool forward)
    {
        var sign = forward ? 1 : -1;
        switch (window.Length)
        {
            case IterationLength.Day:
                var day = Worked(forward ? window.Last.AddDays(1) : window.First.AddDays(-1), Usable(week), forward);
                return window with { First = day, Last = day };

            case IterationLength.Week:
                return window with { First = window.First.AddDays(7 * sign), Last = window.Last.AddDays(7 * sign) };

            case IterationLength.TwoWeeks:
                return window with { First = window.First.AddDays(14 * sign), Last = window.Last.AddDays(14 * sign) };

            default:
                var first = window.First.AddMonths(sign);
                return window with { First = first, Last = first.AddMonths(1).AddDays(-1) };
        }
    }

    /// <summary>The first worked date from <paramref name="from"/>, that date included, in
    /// the direction asked. A run of blocked dates longer than any a person can set falls
    /// back to Monday to Friday, so the walk always ends.</summary>
    private static DateOnly Worked(DateOnly from, WorkingHours week, bool forward)
    {
        var step = forward ? 1 : -1;
        var day = from;
        for (var i = 0; i < DaySearchLimit; i++, day = day.AddDays(step))
        {
            if (week.IsWorked(day)) return day;
        }

        return ReferenceEquals(week, WorkingHours.Default) ? from : Worked(from, WorkingHours.Default, forward);
    }

    /// <summary>The week as given, or Monday to Friday when it works no weekday at all.</summary>
    private static WorkingHours Usable(WorkingHours week) =>
        WorkingHours.Week.Any(week.IsWorked) ? week : WorkingHours.Default;
}
