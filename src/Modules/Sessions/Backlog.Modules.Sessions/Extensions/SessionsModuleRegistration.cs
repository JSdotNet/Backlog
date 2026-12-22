using Backlog.Modules.Sessions.Mcp;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sessions.Extensions;

/// <summary>
/// The module's composition root for its use cases (local ADR 0085 §6): every tool's handler under
/// its handler interface, each wrapped in the pipeline — transient, as each takes only the ports the
/// host composed, which <see cref="SessionsAdapterRegistration"/>, <c>AddSessionsWorkspaceStores</c>,
/// <c>AddSessionsSqlite</c> and <c>AddSessionsSync</c> register.
/// </summary>
public static class SessionsModuleRegistration
{
    public static IServiceCollection AddSessionsModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The handlers are added, not tried, as each comes wrapped in its pipeline: a second call adds
        // none of them twice.
        if (services.Any(descriptor => descriptor.ServiceType == typeof(IQueryHandler<ListSessions.Query, SessionsPayload>))) return services;

        return services.AddHandlers(SessionsMcpTools.AddToolHandlers);
    }
}
