using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="RefreshDrift.Command"/> over the module's cache, <see cref="IDriftInsights"/>.</summary>
public sealed class RefreshDriftHandler(IDriftInsights driftInsights) : ICommandHandler<RefreshDrift.Command>
{
    public Task Handle(RefreshDrift.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        driftInsights.Invalidate();
        return Task.CompletedTask;
    }
}
