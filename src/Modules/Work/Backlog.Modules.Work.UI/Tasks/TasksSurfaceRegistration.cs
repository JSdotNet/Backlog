using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Services;
using Backlog.Modules.Work.UI.Goals;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// Puts the Work module's two task views in the shell as view-group
/// <see cref="ShellSurface"/>s (local ADR 0098 §2): Tasks and Board, the one task list
/// read two ways. The Calendar is its own module's surface (local ADR 0099).
/// </summary>
/// <remarks>
/// Safe to call twice, so a second composition does not trip the catalog's duplicate-id
/// refusal. Also adds the per-window <see cref="TasksViewWiring"/> and
/// <see cref="PlanImpedimentReader"/> (local ADR 0097 §1).
/// </remarks>
public static class TasksSurfaceRegistration
{
    /// <summary>The views' places in the header, lowest first: Tasks, then Board; the
    /// Calendar registers after them, then the Roadmap, and Goals last.</summary>
    public const int TasksOrder = 10;
    public const int BoardOrder = 20;

    public static IServiceCollection AddTasksSurfaces(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Scoped, so the container lets go of its Changed subscription with the window.
        services.TryAddScoped(provider => new PlanImpedimentReader(
            provider.GetService<IQueryHandler<ListImpediments.Query, IReadOnlyList<ImpedimentDto>>>(),
            provider.GetService<IImpedimentChangeNotice>()));

        if (services.Any(descriptor => descriptor.ServiceType == typeof(ShellSurface)
                && descriptor.ImplementationInstance is ShellSurface { Id: TasksSurfaceQuery.SurfaceId }))
        {
            return services;
        }

        services.AddSingleton(new ShellSurface(
            TasksSurfaceQuery.SurfaceId,
            "Tasks",
            ShellSurfaceGroup.View,
            TasksOrder,
            typeof(TasksSurface),
            QueryKeys: TasksSurfaceQuery.TasksKeys));
        services.AddSingleton(new ShellSurface(
            TasksSurfaceQuery.BoardId,
            "Board",
            ShellSurfaceGroup.View,
            BoardOrder,
            typeof(BoardSurface),
            QueryKeys: TasksSurfaceQuery.BoardKeys));

        services.TryAddScoped<TasksViewWiring>();

        return services;
    }
}
