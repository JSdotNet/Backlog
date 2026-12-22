namespace Backlog.Modules.Calendar;

/// <summary>
/// When the Tasks layer owes a read (local ADR 0099 §2): kept apart from its read port, which only
/// answers reads. <c>FileSystem/TasksCalendarTasks</c> answers both over the same instance.
/// </summary>
public interface ICalendarTaskChanges
{
    /// <summary>Raised after a task was written, or the task store moved. It may arrive on any thread.</summary>
    event Action? Changed;
}
