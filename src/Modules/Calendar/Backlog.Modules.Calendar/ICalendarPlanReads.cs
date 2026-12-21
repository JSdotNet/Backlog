using Backlog.Modules.Calendar.Contracts.DataTransferObjects;

namespace Backlog.Modules.Calendar;

/// <summary>
/// The Plans layer's read port (local ADR 0085 §6, local ADR 0099 §2): each plan's window, the
/// roadmap's milestones and the plans still on the shelf, as Work's plan surface answers them.
/// <c>FileSystem/RoadmapCalendarPlans</c> answers it; <see cref="GetCalendarPlans"/> reads through it.
/// </summary>
public interface ICalendarPlanReads
{
    /// <summary>Raised after the plan, its gathered work or the pace changed. It may arrive on
    /// any thread.</summary>
    event Action? Changed;

    /// <summary>The plans as they stand on <paramref name="today"/>.</summary>
    Task<CalendarPlansDto> ReadAsync(DateOnly today, CancellationToken cancellationToken = default);
}
