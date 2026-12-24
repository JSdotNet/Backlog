using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetSpendByDay.Query"/> over the module's derivation, <see cref="ICostInsights"/>.</summary>
public sealed class GetSpendByDayHandler(ICostInsights costInsights) : IQueryHandler<GetSpendByDay.Query, InsightResult<SpendByDayInsight>>
{
    public Task<InsightResult<SpendByDayInsight>> Handle(GetSpendByDay.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return costInsights.GetByDayAsync(cancellationToken);
    }
}
