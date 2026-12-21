using Backlog.Modules.Work.Abstractions.Tasks.Connectors;
using Backlog.Modules.Work.Tasks.Features.CompleteLinkedTask;
using Backlog.Modules.Work.Tasks.Features.DeleteDisconnectedLinkedTasks;
using Backlog.Modules.Work.Tasks.Features.RestoreDeletedLinkedTasks;
using Backlog.Modules.Work.Tasks.Features.SyncLinkedTasks;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Work.Tasks.Extensions;

/// <summary>
/// How a host brings in linked tasks: the connectors it ships, the sync that runs them,
/// the timer, and the write-back that finishes their items at the source.
/// <para>
/// Separate from <see cref="TasksModuleRegistration.AddTasksModule"/> because the sync needs
/// an <see cref="IConnectedTargets"/> only a desktop head provides; outside the abstractions
/// because a container is not part of the published language.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0096 §13</remarks>
public static class LinkedTaskSyncRegistration
{
    /// <summary>Registers a connector. Adding the same one twice registers it
    /// once.</summary>
    public static IServiceCollection AddTaskConnector<TConnector>(this IServiceCollection services)
        where TConnector : class, ITaskConnector
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Singleton<ITaskConnector, TConnector>());
        return services;
    }

    /// <summary>
    /// Registers the sync and its timer, the write-back a save asks for when it
    /// finishes a linked task, the delete of what a disconnected source left
    /// behind, and the restore of a connected target's deleted tasks. The host registers the
    /// <see cref="IConnectedTargets"/> store, and resolves
    /// <see cref="LinkedTaskSyncWorker"/> once after building, or the timer never
    /// starts.
    /// </summary>
    public static IServiceCollection AddLinkedTaskSync(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.AddHandlers(handlers =>
        {
            handlers.AddScoped<ICommandHandler<SyncLinkedTasksCommand, Result<LinkedTaskSyncSummary>>, SyncLinkedTasksCommandHandler>();

            // Write-back rides on the same registration: it needs the same connectors and
            // the same connected targets, so a head that syncs linked tasks can finish
            // them at the source, and one that does not leaves the save asking nobody.
            handlers.AddScoped<ICommandHandler<CompleteLinkedTaskCommand, Result<LinkedTaskWriteBackOutcome>>, CompleteLinkedTaskCommandHandler>();

            // Deleting what a disconnected source left behind needs the same connected
            // targets the sync reads, to tell a disconnected source from a connected one.
            handlers.AddScoped<IQueryHandler<ListDisconnectedSourcesQuery, IReadOnlyList<DisconnectedSource>>, ListDisconnectedSourcesQueryHandler>();
            handlers.AddScoped<ICommandHandler<DeleteDisconnectedLinkedTasksCommand, Result<int>>, DeleteDisconnectedLinkedTasksCommandHandler>();

            // Restoring a connected target's deleted tasks reads the same targets, to
            // refuse a pair disconnected since its card offered the restore.
            handlers.AddScoped<IQueryHandler<ListDeletedLinkedSourcesQuery, IReadOnlyList<DeletedLinkedSource>>, ListDeletedLinkedSourcesQueryHandler>();
            handlers.AddScoped<ICommandHandler<RestoreDeletedLinkedTasksCommand, Result<int>>, RestoreDeletedLinkedTasksCommandHandler>();
        });

        // One, because the schedule is what it holds: a second would be a second
        // timer running the same targets.
        services.TryAddSingleton<LinkedTaskSyncWorker>();

        // The same worker behind the port the settings screen's "Sync now" asks, so
        // a request and the timer share one run at a time rather than racing.
        services.TryAddSingleton<ILinkedTaskSync>(provider => provider.GetRequiredService<LinkedTaskSyncWorker>());

        services.TryAddSingleton<ILinkedTaskWriteBack, LinkedTaskWriteBack>();

        services.TryAddScoped<IDisconnectedLinkedTasks, DisconnectedLinkedTasks>();

        services.TryAddScoped<IDeletedLinkedTasks, DeletedLinkedTasks>();

        return services;
    }
}
