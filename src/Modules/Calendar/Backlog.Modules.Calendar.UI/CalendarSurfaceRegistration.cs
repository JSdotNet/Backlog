using global::Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Calendar.UI;

/// <summary>
/// Puts the Calendar in the shell as a takeover-group <see cref="ShellSurface"/> in one window of
/// its own, with repository chips of its own, never the main window's screen. Always offered.
/// Safe to call twice.
/// </summary>
/// <remarks>Decision: local ADR 0098 §2, local ADR 0098 §6 and local ADR 0099 §6</remarks>
public static class CalendarSurfaceRegistration
{
    /// <summary>The Calendar's id: what a route, a tool and a link name.</summary>
    public const string SurfaceId = "calendar";

    /// <summary>The Calendar's place in the catalog: after the Devbook (20) and the Brain (21),
    /// before Events (25).</summary>
    public const int Order = 22;

    public static IServiceCollection AddCalendarSurface(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(ShellSurface)
                && descriptor.ImplementationInstance is ShellSurface { Id: SurfaceId }))
        {
            return services;
        }

        services.AddSingleton(new ShellSurface(
            SurfaceId,
            "Calendar",
            ShellSurfaceGroup.Takeover,
            Order,
            typeof(CalendarSurface))
        {
            Window = new ShellSurfaceWindow(Single: true, ShowInMainWindow: false, Served: true, OwnScope: true),
        });

        return services;
    }
}
