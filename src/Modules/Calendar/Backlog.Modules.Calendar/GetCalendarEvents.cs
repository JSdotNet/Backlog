using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar;

/// <summary>
/// Read the Events layer (local ADR 0085 §6): what the Events layer's read policy asks when a
/// read is owed. It projects through <see cref="ICalendarEventReads"/>.
/// </summary>
public static class GetCalendarEvents
{
    /// <summary>The events and their key dates.</summary>
    public sealed record Query;

    public sealed class Handler(ICalendarEventReads events) : IQueryHandler<Query, CalendarEventsDto>
    {
        public Task<CalendarEventsDto> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            return events.ReadAsync(cancellationToken);
        }
    }
}
