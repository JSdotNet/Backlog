namespace Backlog.SharedKernel;

/// <summary>
/// A duration as an exact decimal, counted from its ticks rather than converted from
/// <see cref="TimeSpan.TotalHours"/>.
/// <para>
/// The double holds the nearest binary fraction (7.00499… for 7.005 hours), which a
/// <c>(decimal)</c> cast keeps whole since .NET 11, so a figure rounded to the hundredth
/// lands a cent low. Ticks divide exactly, the same on every runtime.
/// </para>
/// </summary>
public static class ExactDuration
{
    /// <summary>The duration in hours, exactly.</summary>
    public static decimal Hours(TimeSpan span) => (decimal)span.Ticks / TimeSpan.TicksPerHour;

    /// <summary>The duration in seconds, exactly.</summary>
    public static decimal Seconds(TimeSpan span) => (decimal)span.Ticks / TimeSpan.TicksPerSecond;

    /// <summary>What share of <paramref name="whole"/> <paramref name="part"/> is, exactly;
    /// zero for an empty whole.</summary>
    public static decimal Share(TimeSpan part, TimeSpan whole) =>
        whole.Ticks == 0 ? 0m : (decimal)part.Ticks / whole.Ticks;
}
