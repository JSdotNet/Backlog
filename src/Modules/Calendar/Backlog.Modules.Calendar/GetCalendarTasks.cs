using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar;

/// <summary>
/// Read the Tasks layer for a window (local ADR 0085 §6): what the Tasks layer's read policy
/// asks when a read is owed. It projects through <see cref="ICalendarTaskReads"/>.
/// </summary>
public static class GetCalendarTasks
{
    /// <summary>The tasks due in <paramref name="Window"/> and the hours planned in it.</summary>
    public sealed record Query(CalendarWindow Window);

    public sealed class Handler(ICalendarTaskReads tasks) : IQueryHandler<Query, CalendarTasksDto>
    {
        public Task<CalendarTasksDto> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            ArgumentNullException.ThrowIfNull(query.Window);
            return tasks.ReadAsync(query.Window, cancellationToken);
        }
    }
}
