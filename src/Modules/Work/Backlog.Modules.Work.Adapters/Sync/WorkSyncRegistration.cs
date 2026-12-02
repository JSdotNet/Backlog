using Backlog.Modules.Sync.Abstractions.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Work.Adapters.Sync;

/// <summary>Work's half of the task exchange: what a head that replicates tasks registers
/// beside <c>AddTaskSyncClient</c>.</summary>
public static class WorkSyncRegistration
{
    /// <summary>
    /// Registers <see cref="TaskReplication"/> behind <see cref="ITaskReplication"/>. It needs
    /// the head's <c>ITaskRepository</c>, and takes the module's change signal and the
    /// host's clock and logging when they are registered. Transient, like the exchange that
    /// asks for it.
    /// </summary>
    public static IServiceCollection AddWorkSync(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<ITaskReplication, TaskReplication>();

        return services;
    }
}
