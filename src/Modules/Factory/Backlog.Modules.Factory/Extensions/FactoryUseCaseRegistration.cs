using System.Text.Json.Nodes;

using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Mcp;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Factory.Extensions;

/// <summary>
/// The Factory's use cases - the sequencer's tools and the reads and writes the Factory tab sends -
/// registered in one place (local ADR 0085 §6, "One registration"), each wrapped in its kind's
/// pipeline. The handlers run over what <c>AddFactoryModule()</c> and <c>AddFactory()</c>
/// register, or a test's fakes of them.
/// </summary>
public static class FactoryUseCaseRegistration
{
    /// <summary>
    /// Registers every Factory handler under the interface a caller asks for. Idempotent, so the
    /// module's registration and a host that needs the handlers alone - a tab test over fake ports -
    /// can both call it.
    /// </summary>
    /// <param name="services">The host's services.</param>
    public static IServiceCollection AddFactoryUseCases(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(IQueryHandler<GetConfiguration.Query, JsonObject>))) return services;

        return services.AddHandlers(handlers =>
        {
            FactoryMcpTools.AddToolHandlers(handlers);
            // The Factory tab's reads and writes, published in Factory.Contracts.
            handlers.AddTransient<IQueryHandler<ReadFactoryConfiguration.Query, FactoryConfigurationRead>, ReadFactoryConfigurationHandler>();
            handlers.AddTransient<ICommandHandler<SaveFactoryConfiguration.Command, FactorySaveResult>, SaveFactoryConfigurationHandler>();
            handlers.AddTransient<ICommandHandler<ExportFactoryConfiguration.Command, FactoryExportResult>, ExportFactoryConfigurationHandler>();
            handlers.AddTransient<ICommandHandler<DiscardFactoryDraft.Command, FactoryConfigurationRead>, DiscardFactoryDraftHandler>();
            handlers.AddTransient<IQueryHandler<ReadEditedAutonomy.Query, AutonomyRecord>, ReadEditedAutonomyHandler>();
            handlers.AddTransient<IQueryHandler<CheckAutonomyRaise.Query, AutonomyPreconditions>, CheckAutonomyRaiseHandler>();
            handlers.AddTransient<ICommandHandler<ProposeAutonomyPolicy.Command, AutonomySettingsResult>, ProposeAutonomyPolicyHandler>();
            handlers.AddTransient<ICommandHandler<SaveProtectedPaths.Command, AutonomySettingsResult>, SaveProtectedPathsHandler>();
            handlers.AddTransient<ICommandHandler<RaiseAutonomy.Command, AutonomyChangeResult>, RaiseAutonomyHandler>();
            handlers.AddTransient<ICommandHandler<LowerAutonomy.Command, AutonomyChangeResult>, LowerAutonomyHandler>();
            handlers.AddTransient<IQueryHandler<FindFactoryPause.Query, FactoryPause?>, FindFactoryPauseHandler>();
            handlers.AddTransient<ICommandHandler<ResumeFactory.Command, bool>, ResumeFactoryHandler>();
        });
    }
}
