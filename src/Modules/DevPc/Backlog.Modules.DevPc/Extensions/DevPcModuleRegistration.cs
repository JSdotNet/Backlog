using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.DevPc.Extensions;

/// <summary>
/// Registers Dev PC Management: the use cases its screens send (local ADR 0085 §6), each wrapped in
/// its kind's pipeline. The host registers the <see cref="IDevToolService"/> the handlers run over.
/// </summary>
public static class DevPcModuleRegistration
{
    /// <summary>Everything the module needs in a host: its use cases.</summary>
    /// <param name="services">The host's services.</param>
    public static IServiceCollection AddDevPcModule(this IServiceCollection services) => services.AddDevPcUseCases();

    /// <summary>
    /// Registers every Dev PC handler under the interface a caller asks for. Idempotent, so the
    /// module's registration and a host that needs the handlers alone - a pane test - can both call it.
    /// </summary>
    /// <param name="services">The host's services.</param>
    public static IServiceCollection AddDevPcUseCases(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(IQueryHandler<ListDevTools.Query, DevToolCatalog>))) return services;

        return services.AddHandlers(handlers =>
        {
            handlers.AddTransient<ICommandHandler<UpdateDevTool.Command, DevToolActionResult>, UpdateDevToolHandler>();
            handlers.AddTransient<ICommandHandler<UpdateAllDevTools.Command, DevToolActionResult>, UpdateAllDevToolsHandler>();
            handlers.AddTransient<ICommandHandler<UpdateDevToolPlugins.Command, DevToolActionResult>, UpdateDevToolPluginsHandler>();
            handlers.AddTransient<ICommandHandler<EnableDevTool.Command, DevToolActionResult>, EnableDevToolHandler>();
            handlers.AddTransient<ICommandHandler<DisableDevTool.Command, DevToolActionResult>, DisableDevToolHandler>();
            handlers.AddTransient<ICommandHandler<FollowDevToolList.Command, DevToolActionResult>, FollowDevToolListHandler>();
            handlers.AddTransient<ICommandHandler<AcknowledgeDevTool.Command, DevToolActionResult>, AcknowledgeDevToolHandler>();
            handlers.AddTransient<ICommandHandler<CreateDevToolCatalog.Command, DevToolActionResult>, CreateDevToolCatalogHandler>();
            handlers.AddTransient<ICommandHandler<CreateDevToolCatalogFromMachine.Command, DevToolActionResult>, CreateDevToolCatalogFromMachineHandler>();
            handlers.AddTransient<ICommandHandler<AddDevTool.Command, DevToolActionResult>, AddDevToolHandler>();
            handlers.AddTransient<ICommandHandler<RemoveDevTool.Command, DevToolActionResult>, RemoveDevToolHandler>();
            handlers.AddTransient<ICommandHandler<ImportDevTools.Command, DevToolActionResult>, ImportDevToolsHandler>();
            handlers.AddTransient<ICommandHandler<RemoveCachedDevToolVersion.Command, DevToolActionResult>, RemoveCachedDevToolVersionHandler>();
            handlers.AddTransient<ICommandHandler<RemoveStaleDevToolCache.Command, DevToolActionResult>, RemoveStaleDevToolCacheHandler>();
            handlers.AddTransient<ICommandHandler<SaveDevToolLastRun.Command>, SaveDevToolLastRunHandler>();
            handlers.AddTransient<IQueryHandler<ListDevTools.Query, DevToolCatalog>, ListDevToolsHandler>();
            handlers.AddTransient<IQueryHandler<ReadDevToolLastRun.Query, DevToolLastRun?>, ReadDevToolLastRunHandler>();
        });
    }
}
