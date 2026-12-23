namespace Backlog.SharedKernel;

/// <summary>
/// The calendar week, Monday first — the week <see cref="WorkingHours.Week"/> reads in,
/// and the one the Insights view, the roadmap, iterations and the phone's goal page each
/// bucket by. A week that starts on another day is <c>RoadmapWindow.StartOfWeek</c>'s
/// or <see cref="UsageWeekReset"/>'s question. It is named for the week, not for the Calendar
/// context: Work's contracts read it as much as the Calendar's screens do, so it stays in the
/// kernel under a name no context owns (local ADR 0085 §5).
/// </summary>
public static class MondayWeek
{
    /// <summary>The Monday on or before <paramref name="day"/>: the first day of the week
    /// it falls in.</summary>
    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
}
