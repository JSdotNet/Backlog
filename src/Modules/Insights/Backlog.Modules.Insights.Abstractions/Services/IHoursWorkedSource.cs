namespace Backlog.Modules.Insights.Abstractions.Services;

/// <summary>One local date's hours worked, split by that date's office hours (local ADR 0096 §11).</summary>
/// <param name="Date">The local date.</param>
/// <param name="Inside">The part of the person's working stretches on this date inside its
/// office hours; zero on a date with no office hours.</param>
/// <param name="Outside">The rest of the stretches on this date.</param>
/// <param name="Planned">The date's working hours: its weekday's end minus its start
/// when the date is worked, zero when it is not.</param>
/// <remarks>Rule: .devbook/domain/insights/requirements.md#hours-worked</remarks>
public sealed record HoursWorkedDay(DateOnly Date, TimeSpan Inside, TimeSpan Outside, TimeSpan Planned)
{
    /// <summary>Every hour worked on the date, inside office hours and outside them.</summary>
    public TimeSpan Actual => Inside + Outside;
}

/// <summary>
/// PORT — how long the person worked on each date, and how much of it fell inside the
/// hours they meant to work. The adapter decides how far back to read, since a working
/// stretch is only whole with the turns before the window. Names no Sessions type.
/// </summary>
/// <remarks>Rule: .devbook/domain/insights/features.md#hours-worked</remarks>
public interface IHoursWorkedSource
{
    /// <summary>
    /// One entry per local date from <paramref name="from"/> through
    /// <paramref name="through"/>, both inclusive, oldest first; a date with no work has zero
    /// inside and outside, and a date not yet begun keeps its planned hours.
    /// </summary>
    /// <returns>Null when the hours cannot be stated — no agent activity is read, or the
    /// Sessions area is off — which differs from a range nobody worked.</returns>
    /// <exception cref="Exception">The activity could not be read. Not caught: an empty
    /// answer would say the hours were read and came to nothing.</exception>
    Task<IReadOnlyList<HoursWorkedDay>?> ReadAsync(
        DateOnly from,
        DateOnly through,
        CancellationToken cancellationToken = default);
}
