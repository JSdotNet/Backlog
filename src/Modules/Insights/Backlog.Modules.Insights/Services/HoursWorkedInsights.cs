using Backlog.Modules.Insights.Abstractions;
using Backlog.Modules.Insights.Abstractions.Insights;
using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Insights.Services;

/// <summary>
/// The hours worked over the Insights view's window, per local day and per calendar week,
/// split by office hours (local ADR 0019, §7).
/// </summary>
/// <remarks>
/// <para>
/// From the Monday of the week the scope's window starts in to today, in local calendar
/// weeks, Monday first; the current week sets its planned hours so far beside those worked.
/// </para>
/// <para>
/// The split is the adapter's; this lays the dates out and adds them up. No cache: the
/// source reads through the activity cache.
/// </para>
/// Rule: .devbook/domain/insights/requirements.md#requirement-a-week-sums-its-days
/// </remarks>
internal sealed class HoursWorkedInsights(IHoursWorkedSource source, TimeProvider time) : IHoursWorkedInsights
{
    public async Task<InsightResult<HoursWorkedInsight>> GetHoursWorkedAsync(
        InsightsScope scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        var first = CalendarWeek.MondayOf(today.AddDays(-7 * scope.Weeks));

        IReadOnlyList<HoursWorkedDay>? read;
        try
        {
            read = await source.ReadAsync(first, today, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return InsightResult<HoursWorkedInsight>.Unavailable(
                $"Hours worked are unavailable: the agent activity could not be read. {exception.Message}");
        }

        if (read is null)
        {
            return InsightResult<HoursWorkedInsight>.Unavailable(
                "Hours worked are unavailable: the Sessions area is switched off, or this app reads no agent activity.");
        }

        var days = read
            .Where(day => day.Date >= first && day.Date <= today)
            .OrderBy(day => day.Date)
            .Select(day => new HoursWorkedPeriod(day.Date, day.Date, day.Inside, day.Outside, day.Planned))
            .ToList();

        var weeks = days
            .GroupBy(day => CalendarWeek.MondayOf(day.From))
            .Select(week => new HoursWorkedPeriod(
                week.Key,
                week.Max(day => day.Through),
                Sum(week, day => day.Inside),
                Sum(week, day => day.Outside),
                Sum(week, day => day.Planned)))
            .ToList();

        return InsightResult<HoursWorkedInsight>.Ready(new HoursWorkedInsight(days, weeks));
    }

    private static TimeSpan Sum(IEnumerable<HoursWorkedPeriod> days, Func<HoursWorkedPeriod, TimeSpan> of) =>
        TimeSpan.FromTicks(days.Sum(day => of(day).Ticks));
}
