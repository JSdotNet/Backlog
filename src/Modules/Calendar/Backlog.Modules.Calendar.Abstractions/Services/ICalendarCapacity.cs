namespace Backlog.Modules.Calendar.Abstractions.Services;

/// <summary>
/// The hours worked a day, as the Calendar sets a day's planned hours against it (local
/// ADR 0099 §2); answered read-only from Work's Hours and Days off settings.
/// </summary>
/// <remarks>Rule: .devbook/domain/calendar/requirements.md#requirement-planned-hours-move-no-plan</remarks>
public interface ICalendarCapacity
{
    /// <summary>Raised after the working week or a day off changed. It may arrive on any
    /// thread.</summary>
    event Action? Changed;

    /// <summary>The hours worked on <paramref name="day"/>: its weekday's hours in the
    /// working week, or zero for a day not worked — a weekend the week leaves off, or a
    /// day off.</summary>
    decimal HoursOn(DateOnly day);
}
