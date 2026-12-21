namespace Backlog.Modules.Calendar;

/// <summary>
/// Every refusal a Calendar write answers with of its own. The messages are what the Calendar
/// shows, so they are written for a person; a refusal of the owning context's command is passed
/// on in that context's words.
/// </summary>
internal static class CalendarErrors
{
    /// <summary>A task write in a host composed without Tasks.</summary>
    public static readonly Error NoTasks = Error.NotFound(
        "calendar.tasks.none",
        "There are no tasks on this Calendar.");

    /// <summary>A day's hours set for a task deleted since the Calendar read it.</summary>
    public static readonly Error TaskGone = Error.NotFound(
        "calendar.task.gone",
        "That task no longer exists.");

    /// <summary>A plan dropped on a day after it left the shelf, or in a host with no roadmap.</summary>
    public static Error NotOnTheShelf(string bare) => Error.Conflict(
        "calendar.plan.not_on_shelf",
        $"+{bare} is no longer waiting on the shelf.");
}
