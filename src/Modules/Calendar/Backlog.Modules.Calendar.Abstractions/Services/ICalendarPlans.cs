using Backlog.Modules.Calendar.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Calendar.Abstractions.Services;

/// <summary>
/// The Plans layer port the Calendar owns (local ADR 0099 §2): each planned window, each
/// milestone and the shelf, and starting a shelf plan's window on a day. The windows are
/// the roadmap's own, so nothing in the Calendar sizes one.
/// </summary>
/// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-a-shelf-plan-starts-where-it-is-dropped</remarks>
public interface ICalendarPlans
{
    /// <summary>Raised after the plan changed, whichever caller changed it. It may arrive
    /// on any thread.</summary>
    event Action? Changed;

    /// <summary>The plan as it reads on <paramref name="today"/>: the windows the roadmap
    /// would draw today, its milestones, and its shelf.</summary>
    Task<CalendarPlansDto> ReadAsync(DateOnly today, CancellationToken cancellationToken = default);

    /// <summary>
    /// Puts the shelf plan tagged <paramref name="tag"/> on the roadmap with its window
    /// opening on <paramref name="start"/>, its end counted by the roadmap from the plan's
    /// points and the pace in use. Answers the refusal in words when the roadmap refused,
    /// or null.
    /// </summary>
    Task<string?> StartAsync(string tag, DateOnly start, CancellationToken cancellationToken = default);
}
