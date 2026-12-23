using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Devbook.Extensions;

/// <summary>
/// Puts a page's click demo in the shell as a <see cref="ShellSurface"/> of its own
/// (local ADR 0043 §1), the one a demo's New window opens. The header never offers it:
/// it opens on a demo. Safe to call twice, as <c>AddDevbookSurface</c> is.
/// </summary>
public static class DevbookDemoSurfaceRegistration
{
    /// <summary>Its place among the takeovers: after every one the header draws, as the
    /// agent request window's is. It is in no header group, so the number only orders
    /// the catalog.</summary>
    public const int Order = 95;

    public static IServiceCollection AddDevbookDemoSurface(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(ShellSurface)
                && descriptor.ImplementationInstance is ShellSurface { Id: DevbookDemoSurfaceQuery.SurfaceId }))
        {
            return services;
        }

        services.AddSingleton(new ShellSurface(
            DevbookDemoSurfaceQuery.SurfaceId,
            "Demo",
            ShellSurfaceGroup.Takeover,
            Order,
            typeof(DevbookDemoSurface),
            null,
            DevbookDemoSurfaceQuery.Keys));

        return services;
    }
}
