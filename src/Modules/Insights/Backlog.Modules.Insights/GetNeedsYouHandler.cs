using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetNeedsYou.Query"/> over the module's derivation, <see cref="IAttentionInsights"/>.</summary>
public sealed class GetNeedsYouHandler(IAttentionInsights attentionInsights) : IQueryHandler<GetNeedsYou.Query, NeedsYouInsight>
{
    public Task<NeedsYouInsight> Handle(GetNeedsYou.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return attentionInsights.GetNeedsYouAsync(query.Scope, cancellationToken);
    }
}
