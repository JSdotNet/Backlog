using Backlog.Modules.DevPc.Contracts;
using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.Sessions.Contracts;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.DevPc.Extensions;

/// <summary>
/// Registers Dev PC Management: the machine registry over the kernel's device identity and
/// Sessions' records (local ADR 0085 §3), and the use cases the tools pane sends (local ADR 0085
/// §6), each wrapped in its kind's pipeline. The host registers the <see cref="IDevToolService"/>
/// the handlers run over.
/// </summary>
public static class DevPcModuleRegistration
{
    /// <summary>
    /// A host must register <see cref="IDeviceIdentitySource"/> first. The session source is
    /// optional: a host that composes none still knows this machine.
    /// </summary>
    /// <param name="services">The host's services.</param>
    public static IServiceCollection AddDevPcModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IMachineRegistry>(sp => new SessionMachineRegistry(
            sp.GetRequiredService<IDeviceIdentitySource>(),
            sp.GetService<IAgentSessionSource>()));

        return services.AddDevPcUseCases();
    }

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
            handlers.AddTransient<ICommandHandler<EnableDevTool.Command, DevToolActionResult>, EnableDevToolHandler>();
            handlers.AddTransient<ICommandHandler<DisableDevTool.Command, DevToolActionResult>, DisableDevToolHandler>();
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
