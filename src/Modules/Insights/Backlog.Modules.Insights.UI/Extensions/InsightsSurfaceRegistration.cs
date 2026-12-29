using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Insights.UI.Extensions;

/// <summary>
/// Puts Insights in the shell as a takeover-group <see cref="ShellSurface"/> in one window of
/// its own, with repository chips of its own, never the main window's screen. Always offered.
/// Safe to call twice.
/// </summary>
/// <remarks>Decision: local ADR 0098 §2 and local ADR 0098 §6</remarks>
public static class InsightsSurfaceRegistration
{
    /// <summary>The Insights surface's id: what a route, a tool and a link name.</summary>
    public const string SurfaceId = "insights";

    /// <summary>Insights' place in the catalog: after Events (25), before Sessions (30).</summary>
    public const int Order = 26;

    public static IServiceCollection AddInsightsSurface(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(ShellSurface)
                && descriptor.ImplementationInstance is ShellSurface { Id: SurfaceId }))
        {
            return services;
        }

        services.AddSingleton(new ShellSurface(
            SurfaceId,
            "Insights",
            ShellSurfaceGroup.Takeover,
            Order,
            typeof(InsightsSurface),
            null,
            QueryKeys: [InsightsSurface.TabKey])
        {
            Window = new ShellSurfaceWindow(Single: true, ShowInMainWindow: false, Served: true, OwnScope: true),
        });

        return services;
    }
}
