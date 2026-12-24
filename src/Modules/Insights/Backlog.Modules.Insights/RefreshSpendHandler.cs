using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="RefreshSpend.Command"/> over the module's cache, <see cref="ICostInsights"/>.</summary>
public sealed class RefreshSpendHandler(ICostInsights costInsights) : ICommandHandler<RefreshSpend.Command>
{
    public Task Handle(RefreshSpend.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        costInsights.Invalidate();
        return Task.CompletedTask;
    }
}
