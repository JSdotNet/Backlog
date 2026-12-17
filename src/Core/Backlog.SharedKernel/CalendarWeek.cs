namespace Backlog.SharedKernel;

/// <summary>
/// The calendar week, Monday first — the week <see cref="WorkingHours.Week"/> reads in,
/// and the one the Insights view, the roadmap, iterations and the phone's goal page each
/// bucket by. A week that starts on another day is <c>RoadmapWindow.StartOfWeek</c>'s
/// or <see cref="UsageWeekReset"/>'s question.
/// </summary>
public static class CalendarWeek
{
    /// <summary>The Monday on or before <paramref name="day"/>: the first day of the week
    /// it falls in.</summary>
    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
}
