using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetProductivityHeadline.Query"/> over the module's derivation, <see cref="IProductivityInsights"/>.</summary>
public sealed class GetProductivityHeadlineHandler(IProductivityInsights productivityInsights) : IQueryHandler<GetProductivityHeadline.Query, InsightResult<ProductivityHeadline>>
{
    public Task<InsightResult<ProductivityHeadline>> Handle(GetProductivityHeadline.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return productivityInsights.GetHeadlineAsync(query.Scope, cancellationToken);
    }
}
