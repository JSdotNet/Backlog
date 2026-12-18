namespace Backlog.Modules.Insights.Abstractions.Insights;

/// <summary>
/// One provider's spend so far this calendar month, where it is heading by the
/// month's end, and the budget it is set against.
/// </summary>
/// <remarks>
/// <see cref="Projected"/> is <see cref="MonthToDate"/> plus <see cref="AverageDaily"/> times
/// <see cref="DaysLeft"/>. Every amount is in the provider's own currency; <see cref="Budget"/>
/// is null where the person set none, and then nothing is projected past it.
/// Rule: .devbook/domain/insights/requirements.md#requirement-the-month-end-projection-runs-on-the-last-seven-days
/// </remarks>
public sealed record SpendProjection(
    SpendProvider Provider,
    InsightsMoney MonthToDate,
    InsightsMoney AverageDaily,
    InsightsMoney Projected,
    InsightsMoney? Budget,
    DateOnly Through,
    int DaysLeft,
    bool IsEstimate)
{
    /// <summary>True when the provider has a budget and the month-end projection
    /// is above it.</summary>
    public bool IsProjectedPastBudget => Budget is { } budget && Projected.Amount > budget.Amount;
}

/// <summary>The month-end projection, per provider. A provider whose source could
/// not answer is absent rather than present as zero.</summary>
public sealed record SpendProjectionInsight(IReadOnlyList<SpendProjection> Providers)
{
    public static SpendProjectionInsight Empty { get; } = new([]);
}
