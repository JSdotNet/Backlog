using Backlog.Modules.Calendar.Contracts.DataTransferObjects;

namespace Backlog.Modules.Calendar.FileSystem;

/// <summary>The Calendar's Tasks layer read port in a host composed without Tasks (local ADR
/// 0099 §2): always <see cref="CalendarTasksDto.Off"/>, so the Calendar draws its plans and
/// events and offers no Show tasks box, and never says anything changed. Its writes are refused
/// by their handlers, which find no Work command to send.</summary>
internal sealed class NoCalendarTasks : ICalendarTaskReads, ICalendarTaskChanges
{
    public event Action? Changed { add { } remove { } }

    public Task<CalendarTasksDto> ReadAsync(CalendarWindow window, CancellationToken cancellationToken = default) =>
        Task.FromResult(CalendarTasksDto.Off);
}
