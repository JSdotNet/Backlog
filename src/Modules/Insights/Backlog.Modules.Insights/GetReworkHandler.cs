using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetRework.Query"/> over the module's derivation, <see cref="IProductivityInsights"/>.</summary>
public sealed class GetReworkHandler(IProductivityInsights productivityInsights) : IQueryHandler<GetRework.Query, InsightResult<ReworkInsight>>
{
    public Task<InsightResult<ReworkInsight>> Handle(GetRework.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return productivityInsights.GetReworkAsync(query.Scope, cancellationToken);
    }
}
