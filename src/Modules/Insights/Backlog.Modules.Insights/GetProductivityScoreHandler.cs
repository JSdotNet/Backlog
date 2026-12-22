using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetProductivityScore.Query"/> over the module's derivation, <see cref="IProductivityInsights"/>.</summary>
public sealed class GetProductivityScoreHandler(IProductivityInsights productivityInsights) : IQueryHandler<GetProductivityScore.Query, InsightResult<ProductivityScoreInsight>>
{
    public Task<InsightResult<ProductivityScoreInsight>> Handle(GetProductivityScore.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return productivityInsights.GetScoreAsync(query.Scope, cancellationToken);
    }
}
