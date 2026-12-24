using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="RefreshProductivity.Command"/> over the module's cache, <see cref="IProductivityInsights"/>.</summary>
public sealed class RefreshProductivityHandler(IProductivityInsights productivityInsights) : ICommandHandler<RefreshProductivity.Command>
{
    public Task Handle(RefreshProductivity.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        productivityInsights.Invalidate(command.Scope);
        return Task.CompletedTask;
    }
}
