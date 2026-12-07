using System.Globalization;
using System.Runtime.CompilerServices;
using Backlog.SharedKernel.Domain;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>
/// Where a task sits in its My Day: a <see cref="Start"/>, a local wall-clock time
/// of day, and a <see cref="DurationMinutes"/> in whole minutes. 10:45 for 45
/// minutes is one block that runs from 10:45 to 11:30
/// (<c>.devbook/domain/work/domain.task.md#agenda-time</c>).
/// <para>
/// It has no date of its own and no zone: the date is the task's My Day date, and
/// the time is read on the reader's clock, the same as a reminder. That is why the
/// aggregate holds one only while the task has an <c>in_my_day_on</c>.
/// </para>
/// <para>
/// In Abstractions rather than beside the aggregate for the reason
/// <see cref="Recurrence"/> is: the parser produces one, the DTO publishes one and
/// the aggregate holds one.
/// </para>
/// </summary>
public sealed record AgendaTime : IValueObject
{
    /// <summary>What a start written without a duration means.</summary>
    public const int DefaultDurationMinutes = 30;

    private const string StartFormat = "HH:mm";

    /// <summary>An agenda duration is a positive whole number of minutes (local ADR 0079).</summary>
    public static readonly Guard<int> DurationIsPositive = Rule.Guard<int>(
        "work.task.agenda-duration-is-positive",
        minutes => minutes > 0,
        minutes => $"An agenda duration of {minutes} minutes is not a positive number of minutes.");

    /// <summary>A start given no duration runs for <see cref="DefaultDurationMinutes"/>.</summary>
    public static readonly Effect StartAloneIsThirtyMinutes = Rule.Effect("work.task.start-alone-is-thirty-minutes");

    /// <param name="start">The local time of day the block starts at. Seconds are
    /// dropped: the token has minute resolution, and a value that compared unequal
    /// to its own round trip would not be a value object.</param>
    /// <param name="durationMinutes">A positive whole number of minutes, or null for
    /// <see cref="DefaultDurationMinutes"/>.</param>
    public AgendaTime(TimeOnly start, int? durationMinutes = null)
    {
        if (durationMinutes is { } given && !DurationIsPositive.Check(given))
        {
            throw new ArgumentOutOfRangeException(
                nameof(durationMinutes), durationMinutes, "An agenda duration is a positive number of minutes.");
        }

        var duration = new StrongBox<int?>(durationMinutes);
        StartAloneIsThirtyMinutes.Apply(duration, 0, static (minutes, _) => minutes.Value ??= DefaultDurationMinutes);

        Start = new TimeOnly(start.Hour, start.Minute);
        DurationMinutes = duration.Value ?? 0;
    }

    /// <summary>The local time of day the block starts at, to the minute.</summary>
    public TimeOnly Start { get; }

    /// <summary>How long the block runs, in whole minutes.</summary>
    public int DurationMinutes { get; }

    /// <summary>When the block ends, on the same clock. Wraps past midnight the way
    /// <see cref="TimeOnly"/> does; nothing in My Day reads beyond the day.</summary>
    public TimeOnly End => Start.AddMinutes(DurationMinutes);

    /// <summary>The <c>at:</c> value: 24-hour <c>HH:mm</c>, invariant, so the line
    /// round-trips between machines whatever their culture.</summary>
    public string StartToken => Start.ToString(StartFormat, CultureInfo.InvariantCulture);

    /// <summary>Reads an <c>at:</c> value: exactly <c>HH:mm</c>, <c>00:00</c> to
    /// <c>23:59</c>. Since .NET 11 the parse also reads <c>24:00</c>, the end of the
    /// day, as midnight; a value that does not write back the same is refused, so
    /// <c>24:00</c> stays unreadable rather than moving a block to the morning.</summary>
    public static bool TryParseStart(string? value, out TimeOnly start) =>
        TimeOnly.TryParseExact(value, StartFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out start)
        && start.ToString(StartFormat, CultureInfo.InvariantCulture) == value;

    /// <summary>Reads a <c>for:</c> value: a positive whole number followed by
    /// <c>m</c>, such as <c>45m</c>.</summary>
    public static bool TryParseDuration(string? value, out int minutes)
    {
        minutes = 0;
        if (string.IsNullOrEmpty(value) || value.Length < 2 || value[^1] is not ('m' or 'M')) return false;

        return int.TryParse(value.AsSpan(0, value.Length - 1), NumberStyles.None, CultureInfo.InvariantCulture, out minutes)
            && minutes > 0;
    }

    /// <summary>The <c>for:</c> value, such as <c>45m</c>.</summary>
    public static string DurationToken(int minutes) => minutes.ToString(CultureInfo.InvariantCulture) + "m";

    /// <summary>
    /// The agenda time two plain wire values describe, or null when they describe
    /// none. Tolerant the way every other wire field is: a start that does not
    /// read is no agenda time, and a duration that is missing or not positive
    /// means the default, because the start is what places the task.
    /// </summary>
    public static AgendaTime? FromWire(string? start, int? durationMinutes) =>
        TryParseStart(start, out var parsed)
            ? new AgendaTime(parsed, durationMinutes is > 0 ? durationMinutes.Value : null)
            : null;
}
