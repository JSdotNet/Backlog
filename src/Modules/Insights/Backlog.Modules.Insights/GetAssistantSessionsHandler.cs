using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetAssistantSessions.Query"/> over the module's derivation, <see cref="ISessionInsights"/>.</summary>
public sealed class GetAssistantSessionsHandler(ISessionInsights sessionInsights) : IQueryHandler<GetAssistantSessions.Query, InsightResult<AssistantSessionsInsight>>
{
    public Task<InsightResult<AssistantSessionsInsight>> Handle(GetAssistantSessions.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return sessionInsights.GetSessionsAsync(query.Scope, cancellationToken);
    }
}
