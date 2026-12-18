namespace Backlog.Modules.Insights.Abstractions.Insights;

/// <summary>Which assistant a spend figure came from. Kept apart all the way to
/// the screen: the providers report on different terms — an estimate, a metered
/// credit balance, a bill in whatever currency the subscription is charged in —
/// and a single total would hide that.</summary>
public enum SpendProvider
{
    Claude,
    Copilot
}

/// <summary>
/// What each provider is called on screen — the one place that is decided, so the cost
/// cards, the Overview tile, the model table and the weekly brief say the same word for
/// the same provider.
/// <para>
/// Display words only. The <see cref="SpendProvider"/> member names are what settings keys,
/// slugs and test ids are built from, and stay as they are: the company is named for the
/// Claude spend because the report is Anthropic's bill, not the assistant's.
/// </para>
/// </summary>
public static class SpendProviderNames
{
    /// <summary>The provider's name as the screen prints it.</summary>
    public static string DisplayName(this SpendProvider provider) => provider switch
    {
        SpendProvider.Claude => "Anthropic",
        SpendProvider.Copilot => "Copilot",
        _ => provider.ToString()
    };
}

/// <summary>
/// One provider's spend so far this calendar month.
/// </summary>
/// <remarks>
/// <see cref="Spend"/> is what was charged; <see cref="Allowance"/> the part of the month's
/// consumption the plan covered, null where the provider reports none (Claude). Neither is
/// the plan's included credit. <see cref="IsEstimate"/> is true when the provider calls its
/// own figure an estimate.
/// </remarks>
public sealed record MonthlySpend(
    SpendProvider Provider,
    InsightsMoney Spend,
    InsightsMoney? Allowance,
    DateOnly MonthStart,
    DateOnly Through,
    bool IsEstimate)
{
    /// <summary>
    /// What the same provider charged over the same days of last month — the first of
    /// it up to the same day of the month as <see cref="Through"/>, or its last day when
    /// last month was shorter — or null when there is no like-for-like figure: for Copilot,
    /// which bills by the month, and when last month's read failed or came back in another
    /// currency.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-spend-is-compared-with-the-same-days-of-last-month</remarks>
    public InsightsMoney? PreviousSpend { get; init; }
}

/// <summary>Spend this month, per provider. A provider whose source could not
/// answer is absent from the list rather than present as zero.</summary>
public sealed record SpendThisMonthInsight(IReadOnlyList<MonthlySpend> Providers)
{
    public static SpendThisMonthInsight Empty { get; } = new([]);
}

/// <summary>
/// Spend per ISO week, the providers that report by the day added up — what the weekly
/// brief's Cost block reads.
/// </summary>
/// <remarks>
/// One point per ISO week a twelve-week window touches, oldest first, labelled <c>W34</c>;
/// the last is the week today falls in. A week nobody spent in is a zero point. Copilot is
/// not in it: it bills a month as one entry, which has no week.
/// </remarks>
/// <param name="Weeks">Spend per week, oldest first.</param>
/// <param name="Currency">The currency every point is in.</param>
/// <param name="IsEstimate">True when a provider added in calls its figure an estimate.</param>
public sealed record SpendByWeekInsight(IReadOnlyList<InsightPoint> Weeks, string Currency, bool IsEstimate);

/// <summary>
/// Where the money went, by model, across every provider.
/// <para>
/// Rows carry the provider in their detail rather than being split into a table
/// per provider: the question a reader is asking here is which model costs the
/// most, and answering it across tables makes them do the merge by eye.
/// </para>
/// </summary>
public sealed record SpendByModelInsight(IReadOnlyList<InsightRow> Rows)
{
    public static SpendByModelInsight Empty { get; } = new([]);
}
