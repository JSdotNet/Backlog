using Backlog.Modules.Insights.Contracts;
using Backlog.Modules.Insights.Contracts.Insights;
using Backlog.Modules.Insights.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Insights;

/// <summary>Handles <see cref="GetTaskThroughput.Query"/> over the module's derivation, <see cref="ITaskInsights"/>.</summary>
public sealed class GetTaskThroughputHandler(ITaskInsights taskInsights) : IQueryHandler<GetTaskThroughput.Query, InsightResult<TaskThroughputInsight>>
{
    public Task<InsightResult<TaskThroughputInsight>> Handle(GetTaskThroughput.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return taskInsights.GetThroughputAsync(query.Scope, cancellationToken);
    }
}
