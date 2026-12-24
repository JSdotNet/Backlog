using Backlog.Modules.Calendar.Contracts.DataTransferObjects;

namespace Backlog.Modules.Calendar;

/// <summary>
/// The Events layer's read port (local ADR 0085 §6, local ADR 0099 §2): the events the person
/// is going to or considering, and their key dates, as Events' read contract answers them.
/// <c>FileSystem/EventsCalendarEvents</c> answers it; <see cref="GetCalendarEvents"/> reads
/// through it. It raises no change of its own: the layer reads again on a feature switch.
/// </summary>
public interface ICalendarEventReads
{
    /// <summary>The events, or <see cref="CalendarEventsDto.Off"/> while the Events area is off
    /// or in a host composed without Events.</summary>
    Task<CalendarEventsDto> ReadAsync(CancellationToken cancellationToken = default);
}
