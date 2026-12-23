using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetDrift.Query"/> over the module's derivation, <see cref="IDriftInsights"/>.</summary>
public sealed class GetDriftHandler(IDriftInsights driftInsights) : IQueryHandler<GetDrift.Query, InsightResult<DriftInsight>>
{
    public Task<InsightResult<DriftInsight>> Handle(GetDrift.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return driftInsights.GetDriftAsync(query.Scope, cancellationToken);
    }
}
