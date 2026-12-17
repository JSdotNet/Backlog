using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Calendar.UI;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// The Calendar's range and its Show tasks, Show plans and Show events choices, kept per
/// device in the shell's own navigation file beside the view it reopens on — the
/// Calendar's <see cref="ICalendarViewPreferences"/>. An absent <c>calendarTasksShown</c>
/// reads as on; a range this build does not define reads as Month and is kept in the file.
/// </summary>
/// <remarks>Decision: local ADR 0055 §4, local ADR 0056 §4</remarks>
public sealed class ShellCalendarViewPreferences(ShellNavigationStore store) : ICalendarViewPreferences
{
    public CalendarRange Range => ShellTasksViewPreferences.Remembered(store.CalendarRange, CalendarRange.Month);

    public bool TasksShown => store.CalendarTasksShown;

    public bool PlansShown => store.CalendarPlansShown;

    public bool EventsShown => store.CalendarEventsShown;

    public void SetRange(CalendarRange range) => store.SetCalendarRange(range.ToString());

    public void SetTasksShown(bool shown) => store.SetCalendarTasksShown(shown);

    public void SetPlansShown(bool shown) => store.SetCalendarPlansShown(shown);

    public void SetEventsShown(bool shown) => store.SetCalendarEventsShown(shown);
}
