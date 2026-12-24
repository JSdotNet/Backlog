using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetPlanOutlook.Query"/> over the module's derivation, <see cref="ITaskInsights"/>.</summary>
public sealed class GetPlanOutlookHandler(ITaskInsights taskInsights) : IQueryHandler<GetPlanOutlook.Query, InsightResult<PlanInsight>>
{
    public Task<InsightResult<PlanInsight>> Handle(GetPlanOutlook.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return taskInsights.GetPlanAsync(query.Scope, cancellationToken);
    }
}
