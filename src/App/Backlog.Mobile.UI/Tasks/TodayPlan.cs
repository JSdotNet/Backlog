namespace Backlog.Mobile.UI.Tasks;

/// <summary>
/// Today's My Day as the phone's Today screen draws it: one open list, then Done
/// today (<c>.devbook/domain/work/features.task.md#my-day</c>).
/// <para>
/// Pure: handed the day's rows in My Day order and the phone's date, it decides
/// nothing else. A task is done when it is ticked — it carries a
/// <c>completed_on</c> — because the tick is what the phone writes and unwrites;
/// its status plays no part.
/// </para>
/// </summary>
/// <param name="Open">The open tasks: those with an agenda time today first, by
/// start, then the rest in My Day order.</param>
/// <param name="Done">The ticked tasks, in My Day order.</param>
public sealed record TodayPlan(
    IReadOnlyList<TaskViewRow> Open,
    IReadOnlyList<TaskViewRow> Done)
{
    /// <summary>Every task picked for today, open and done.</summary>
    public int Total => Open.Count + Done.Count;

    public static TodayPlan Empty { get; } = new([], []);

    /// <summary>
    /// Orders <paramref name="day"/> — the rows picked for today, in My Day order —
    /// reading each row's slot on <paramref name="today"/>. A task carried over from
    /// an earlier day with Clear My Day overnight off has none
    /// (<see cref="TaskViewRow.AgendaTimeOn"/>), so it shows no time and sits among
    /// the untimed tasks (.devbook/arc42/adr/0032, §5). Tasks that start together
    /// keep their My Day order.
    /// </summary>
    public static TodayPlan For(IEnumerable<TaskViewRow> day, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(day);

        var rows = day.ToList();
        var open = rows.Where(row => !IsTicked(row)).ToList();

        // OrderBy is stable, so the My Day order holds among equal starts and
        // among the untimed, which all sort after every start.
        var ordered = open
            .OrderBy(row => row.AgendaTimeOn(today) is null ? 1 : 0)
            .ThenBy(row => row.AgendaTimeOn(today)?.Start ?? TimeOnly.MinValue)
            .ToList();

        return new TodayPlan(ordered, [.. rows.Where(IsTicked)]);
    }

    /// <summary>Ticked off: the phone's done, and the desktop checkbox's.</summary>
    public static bool IsTicked(TaskViewRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Task.CompletedOn is not null;
    }
}
