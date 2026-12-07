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
    /// Registers <see cref="TaskReplication"/> behind <see cref="ITaskReplication"/>. It needs
    /// the head's <c>ITaskRepository</c>, and takes the module's change signal, each of Work's
    /// document replication ports — roadmap, goals, impediments, impediment edits, stand-up
    /// context, My Day preferences, iteration settings — and the host's clock and logging where
    /// they are registered; a port left out is a document this head does not keep. Transient,
    /// like the exchange that asks for it.
    /// <para>
    /// Also <see cref="RoadmapCatchUp"/> behind <see cref="IRoadmapCatchUp"/>, over the loop's
    /// <see cref="ITaskFeedTrigger"/> (local ADR 0078, decision Q6): the roadmap's first read
    /// waits for this head's first pull.
    /// </para>
    /// </summary>
    public static IServiceCollection AddWorkSync(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<ITaskReplication, TaskReplication>();
        services.TryAddSingleton<IRoadmapCatchUp, RoadmapCatchUp>();

        return services;
    }
}
