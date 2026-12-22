using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetSpendThisMonth.Query"/> over the module's derivation, <see cref="ICostInsights"/>.</summary>
public sealed class GetSpendThisMonthHandler(ICostInsights costInsights) : IQueryHandler<GetSpendThisMonth.Query, InsightResult<SpendThisMonthInsight>>
{
    public Task<InsightResult<SpendThisMonthInsight>> Handle(GetSpendThisMonth.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return costInsights.GetThisMonthAsync(cancellationToken);
    }
}
