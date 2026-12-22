using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.Extensions;

/// <summary>
/// The Insights use cases - the reads and refreshes the surface's parts send - registered in one
/// place (local ADR 0085 §6, "One registration"), each wrapped in its kind's pipeline. The handlers
/// run over the derivations <c>AddInsightsModule()</c> registers, or a test's fakes of them.
/// </summary>
public static class InsightsUseCaseRegistration
{
    /// <summary>
    /// Registers every Insights handler under the interface a caller asks for. Idempotent, so the
    /// module's registration and a host that needs the handlers alone - a pane test over fake
    /// derivations - can both call it.
    /// </summary>
    /// <param name="services">The host's services.</param>
    public static IServiceCollection AddInsightsUseCases(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(IQueryHandler<GetNeedsYou.Query, NeedsYouInsight>))) return services;

        return services.AddHandlers(handlers =>
        {
            handlers.AddTransient<IQueryHandler<GetProductivityHeadline.Query, InsightResult<ProductivityHeadline>>, GetProductivityHeadlineHandler>();
            handlers.AddTransient<IQueryHandler<GetProductivityScore.Query, InsightResult<ProductivityScoreInsight>>, GetProductivityScoreHandler>();
            handlers.AddTransient<IQueryHandler<GetRework.Query, InsightResult<ReworkInsight>>, GetReworkHandler>();
            handlers.AddTransient<IQueryHandler<GetAssistantSessions.Query, InsightResult<AssistantSessionsInsight>>, GetAssistantSessionsHandler>();
            handlers.AddTransient<IQueryHandler<GetTaskThroughput.Query, InsightResult<TaskThroughputInsight>>, GetTaskThroughputHandler>();
            handlers.AddTransient<IQueryHandler<GetPlanOutlook.Query, InsightResult<PlanInsight>>, GetPlanOutlookHandler>();
            handlers.AddTransient<IQueryHandler<GetHoursWorked.Query, InsightResult<HoursWorkedInsight>>, GetHoursWorkedHandler>();
            handlers.AddTransient<IQueryHandler<GetDrift.Query, InsightResult<DriftInsight>>, GetDriftHandler>();
            handlers.AddTransient<IQueryHandler<GetSpendThisMonth.Query, InsightResult<SpendThisMonthInsight>>, GetSpendThisMonthHandler>();
            handlers.AddTransient<IQueryHandler<GetSpendByModel.Query, InsightResult<SpendByModelInsight>>, GetSpendByModelHandler>();
            handlers.AddTransient<IQueryHandler<GetSpendProjection.Query, InsightResult<SpendProjectionInsight>>, GetSpendProjectionHandler>();
            handlers.AddTransient<IQueryHandler<GetSpendByDay.Query, InsightResult<SpendByDayInsight>>, GetSpendByDayHandler>();
            handlers.AddTransient<IQueryHandler<GetSpendByWeek.Query, InsightResult<SpendByWeekInsight>>, GetSpendByWeekHandler>();
            handlers.AddTransient<IQueryHandler<GetNeedsYou.Query, NeedsYouInsight>, GetNeedsYouHandler>();
            handlers.AddTransient<ICommandHandler<RefreshProductivity.Command>, RefreshProductivityHandler>();
            handlers.AddTransient<ICommandHandler<RefreshAssistantSessions.Command>, RefreshAssistantSessionsHandler>();
            handlers.AddTransient<ICommandHandler<RefreshDrift.Command>, RefreshDriftHandler>();
            handlers.AddTransient<ICommandHandler<RefreshSpend.Command>, RefreshSpendHandler>();
        });
    }
}
