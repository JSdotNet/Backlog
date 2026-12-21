using Backlog.Modules.Calendar.Contracts.DataTransferObjects;

namespace Backlog.Modules.Calendar;

/// <summary>
/// The Tasks layer's read port (local ADR 0085 §6, local ADR 0099 §2): the tasks due in a window
/// and the hours planned in it. <c>FileSystem/TasksCalendarTasks</c> answers it over Work's
/// published task handlers; <see cref="GetCalendarTasks"/> reads through it. Which tasks the
/// repository scope keeps is <see cref="Contracts.Services.ICalendarWindowScope"/>'s.
/// </summary>
public interface ICalendarTaskReads
{
    /// <summary>Raised after a task was written, or the task store moved. It may arrive on
    /// any thread.</summary>
    event Action? Changed;

    /// <summary>The tasks due in <paramref name="window"/> and the hours planned in it, or
    /// <see cref="CalendarTasksDto.Off"/> in a host composed without Tasks.</summary>
    Task<CalendarTasksDto> ReadAsync(CalendarWindow window, CancellationToken cancellationToken = default);
}
