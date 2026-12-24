using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="RefreshAssistantSessions.Command"/> over the module's cache, <see cref="ISessionInsights"/>.</summary>
public sealed class RefreshAssistantSessionsHandler(ISessionInsights sessionInsights) : ICommandHandler<RefreshAssistantSessions.Command>
{
    public Task Handle(RefreshAssistantSessions.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        sessionInsights.Invalidate();
        return Task.CompletedTask;
    }
}
