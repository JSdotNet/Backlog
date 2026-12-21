using Backlog.Modules.Calendar.Contracts.DataTransferObjects;

namespace Backlog.Modules.Calendar.Contracts.Services;

/// <summary>
/// The Events layer port the Calendar owns (local ADR 0099 §2): each decided event across
/// its days and each key date on its day. Read-only, and holds no event id; whether events
/// are shown is the Calendar's own view choice.
/// </summary>
public interface ICalendarEvents
{
    /// <summary>The decided events and their key dates as they read now, or
    /// <see cref="CalendarEventsDto.Off"/> while the Events area is switched off.</summary>
    Task<CalendarEventsDto> ReadAsync(CancellationToken cancellationToken = default);
}
