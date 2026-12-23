using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar;

/// <summary>
/// Read the Plans layer for a day (local ADR 0085 §6): what the Plans layer's read policy asks
/// when a read is owed. It projects through <see cref="ICalendarPlanReads"/>.
/// </summary>
public static class GetCalendarPlans
{
    /// <summary>The plans as they stand on <paramref name="Today"/>.</summary>
    public sealed record Query(DateOnly Today);

    public sealed class Handler(ICalendarPlanReads plans) : IQueryHandler<Query, CalendarPlansDto>
    {
        public Task<CalendarPlansDto> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);
            return plans.ReadAsync(query.Today, cancellationToken);
        }
    }
}
