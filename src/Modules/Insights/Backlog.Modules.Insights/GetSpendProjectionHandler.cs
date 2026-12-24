using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetSpendProjection.Query"/> over the module's derivation, <see cref="ICostInsights"/>.</summary>
public sealed class GetSpendProjectionHandler(ICostInsights costInsights) : IQueryHandler<GetSpendProjection.Query, InsightResult<SpendProjectionInsight>>
{
    public Task<InsightResult<SpendProjectionInsight>> Handle(GetSpendProjection.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return costInsights.GetProjectionAsync(cancellationToken);
    }
}
