using Backlog.Modules.Insights.Abstractions.Insights;

namespace Backlog.Modules.Insights.Abstractions.Services;

/// <summary>
/// What the productivity half of the Insights view asks for.
/// <para>
/// Three methods rather than one that returns everything, and that is the
/// independent-parts rule expressed in the contract. A single call would make the
/// slowest source decide when the fastest part renders, and would make one
/// unconfigured provider able to fail the whole surface. Each part awaits its own
/// method, shows its own status, and refreshes on its own.
/// </para>
/// </summary>
public interface IProductivityInsights
{
    Task<InsightResult<ProductivityHeadline>> GetHeadlineAsync(
        InsightsScope scope,
        CancellationToken cancellationToken = default);

    Task<InsightResult<ProductivityScoreInsight>> GetScoreAsync(
        InsightsScope scope,
        CancellationToken cancellationToken = default);

    Task<InsightResult<ReworkInsight>> GetReworkAsync(
        InsightsScope scope,
        CancellationToken cancellationToken = default);

    /// <summary>Drops whatever was cached for this scope, so the next call goes
    /// back to the provider. What a refresh button does.</summary>
    void Invalidate(InsightsScope scope);
}

/// <summary>
/// What the sessions part of the Insights view asks for.
/// <para>
/// The window and the machine narrow the whole answer; the repository scope narrows only
/// the figures cut by repository.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-on-the-sessions-tab-the-chips-narrow-only-the-cut-by-repository</remarks>
public interface ISessionInsights
{
    Task<InsightResult<AssistantSessionsInsight>> GetSessionsAsync(
        InsightsScope scope,
        CancellationToken cancellationToken = default);

    /// <summary>Drops what was read, so the next call goes back to the source. No scope:
    /// one read serves every scope, which is a derivation over the whole report.</summary>
    void Invalidate();
}

/// <summary>
/// What the tasks section of the Insights view asks for.
/// <para>
/// The repository scope and the window narrow the answer; the machine cannot, because a
/// task records no machine it was ticked off on. The parts say so rather than leaving a
/// figure that will not move to explain itself.
/// </para>
/// </summary>
public interface ITaskInsights
{
    Task<InsightResult<TaskThroughputInsight>> GetThroughputAsync(
        InsightsScope scope,
        CancellationToken cancellationToken = default);

    /// <summary>The roadmap items the window shows in the repositories in scope, and
    /// how each one's work stands. Ready with <see cref="PlanInsight.Off"/> when the
    /// roadmap is switched off, because a feature somebody turned off is a state, not a
    /// failure.</summary>
    Task<InsightResult<PlanInsight>> GetPlanAsync(
        InsightsScope scope,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// What the Hours worked part of the Insights view asks for (local ADR 0096 §11).
/// The window narrows the answer; the repository and the machine cannot. No
/// invalidation: the source reads through the activity cache on every call.
/// </summary>
/// <remarks>Rule: .devbook/domain/insights/context.md#runtime</remarks>
public interface IHoursWorkedInsights
{
    /// <summary>The hours worked per day and per calendar week over the scope's window.
    /// Unavailable, with the reason, when the hours cannot be stated or could not be
    /// read — never a window of zeros.</summary>
    Task<InsightResult<HoursWorkedInsight>> GetHoursWorkedAsync(
        InsightsScope scope,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// What the Drift at a glance part of the Insights view asks for: the devbook sync units by
/// direction, each with its last verdict, and the drift issues still open.
/// <para>
/// The repository scope narrows the answer; the window and the machine cannot. Verdicts
/// are read on every call; issues once per repository focus, kept until
/// <see cref="Invalidate"/>, since GitHub limits how often it may be asked.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-the-window-and-machine-do-not-apply-to-devbook-or-cost</remarks>
public interface IDriftInsights
{
    Task<InsightResult<DriftInsight>> GetDriftAsync(
        InsightsScope scope,
        CancellationToken cancellationToken = default);

    /// <summary>Drops the drift issues read so far, so the next call goes back to GitHub.
    /// What a refresh does. No scope, on <see cref="ICostInsights.Invalidate"/>'s
    /// reasoning: a refresh means the issues may have moved in every repository.</summary>
    void Invalidate();
}

/// <summary>
/// What the cost half of the Insights view asks for.
/// <para>
/// No <see cref="InsightsScope"/> anywhere: no provider reports spend per repository,
/// so a scope parameter would accept a narrowing it cannot honour.
/// </para>
/// </summary>
/// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-the-window-and-machine-do-not-apply-to-devbook-or-cost</remarks>
public interface ICostInsights
{
    Task<InsightResult<SpendThisMonthInsight>> GetThisMonthAsync(CancellationToken cancellationToken = default);

    Task<InsightResult<SpendByModelInsight>> GetByModelAsync(CancellationToken cancellationToken = default);

    /// <summary>Each provider's month-end projection against its monthly budget, read
    /// from <see cref="ISpendBudgetSettings"/> on every call so a changed budget counts
    /// without a refresh.</summary>
    Task<InsightResult<SpendProjectionInsight>> GetProjectionAsync(CancellationToken cancellationToken = default);

    /// <summary>This calendar month day by day: the days so far as reported, the days
    /// after today projected from the same seven-day average as
    /// <see cref="GetProjectionAsync"/>, and the sum of the providers' budgets.</summary>
    Task<InsightResult<SpendByDayInsight>> GetByDayAsync(CancellationToken cancellationToken = default);

    /// <summary>Spend per ISO week over the last twelve weeks and this one, from the
    /// providers that report by the day — what the weekly brief's Cost block draws.
    /// <para>
    /// Required, with no default body: an implementation that forgot it would answer
    /// "unavailable" and the brief's Cost block would go quiet with nothing to say why.
    /// </para></summary>
    Task<InsightResult<SpendByWeekInsight>> GetByWeekAsync(CancellationToken cancellationToken = default);

    /// <summary>Drops whatever was cached, so the next call goes back to the providers.</summary>
    void Invalidate();
}
