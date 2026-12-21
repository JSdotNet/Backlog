using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.Modules.Calendar.Contracts.Services;

namespace Backlog.Modules.Calendar.FileSystem;

/// <summary>The Calendar's Events layer port in a host composed without the Events module:
/// always <see cref="CalendarEventsDto.Off"/>, as with the Events area switched off, so the
/// Calendar offers no Show events box and reads nothing.</summary>
internal sealed class NoCalendarEvents : ICalendarEvents
{
    public Task<CalendarEventsDto> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CalendarEventsDto.Off);
}
