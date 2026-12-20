using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Plans.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Work.Adapters.Sync;

/// <summary>Work's half of the task exchange: what a head that replicates tasks registers
/// beside <c>AddTaskSyncClient</c>.</summary>
public static class WorkSyncRegistration
{
    /// <summary>
    /// Registers <see cref="TaskReplication"/> behind <see cref="ITaskReplication"/>, transient like
    /// the exchange that asks for it, over the head's <c>ITaskRepository</c> and whichever of Work's
    /// document replication ports, clock and logging are registered; a port left out is a document
    /// this head does not keep. Also <see cref="RoadmapCatchUp"/> behind <see cref="IRoadmapCatchUp"/>,
    /// over the loop's <see cref="ITaskFeedTrigger"/> (local ADR 0085 §11).
    /// </summary>
    public static IServiceCollection AddWorkSync(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<ITaskReplication, TaskReplication>();
        services.TryAddSingleton<IRoadmapCatchUp, RoadmapCatchUp>();

        return services;
    }
}
