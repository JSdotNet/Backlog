namespace Backlog.Modules.Insights.Abstractions.Insights;

/// <summary>
/// One day of the calendar month on the Cost tab's spend-over-time chart.
/// </summary>
/// <param name="Date">The day.</param>
/// <param name="Amount">What the providers spent that day, or — for a projected day —
/// what they are expected to: the sum of their average daily spend over the last seven
/// days, the same average <see cref="SpendProjection"/> projects the month-end from.</param>
/// <param name="IsProjected">True for a day after today. Drawn apart, so a projection never
/// reads as spend that happened.</param>
public sealed record SpendDay(DateOnly Date, decimal Amount, bool IsProjected);

/// <summary>
/// Spend per day across the whole calendar month: the days so far as reported, the days
/// after today as projected, and the budget the month is set against.
/// </summary>
/// <remarks>
/// One amount per day across the providers that answered, added only in one currency.
/// <see cref="Budget"/> sums the budgets of those that have one, or is null when none has;
/// a provider without one still adds its spend to the bars.
/// Rule: .devbook/domain/insights/requirements.md#requirement-each-providers-spend-stands-alone
/// </remarks>
public sealed record SpendByDayInsight(
    IReadOnlyList<SpendDay> Days,
    string Currency,
    InsightsMoney? Budget,
    bool IsEstimate)
{
    public static SpendByDayInsight Empty { get; } = new([], "USD", null, false);
}
