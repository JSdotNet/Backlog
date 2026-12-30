using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Devbook.UI.Extensions;

/// <summary>
/// Puts the Devbook in the shell as a <see cref="ShellSurface"/> (local ADR 0098 §2);
/// the shell never names <see cref="DevbookSurface"/>. Safe to call twice: a second call
/// adds nothing, so the catalog's duplicate-id refusal is not tripped.
/// </summary>
public static class DevbookSurfaceRegistration
{
    /// <summary>The Devbook's place among the takeovers. The Inbox, which leads the
    /// header, will register below it; the rest of the takeovers above.</summary>
    public const int Order = 20;

    public static IServiceCollection AddDevbookSurface(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(ShellSurface)
                && descriptor.ImplementationInstance is ShellSurface { Id: DevbookSurface.SurfaceId }))
        {
            return services;
        }

        services.AddSingleton(new ShellSurface(
            DevbookSurface.SurfaceId,
            "Devbook",
            ShellSurfaceGroup.Takeover,
            Order,
            typeof(DevbookSurface),
            null,
            DevbookSurfaceQuery.Keys)
        {
            Window = new ShellSurfaceWindow(ShowInMainWindow: false, OneRepository: true, Served: true),
        });

        // Per window, as the window's view state is: which press each window's
        // Devbook already followed.
        services.TryAddScoped<DevbookSurfaceRequests>();

        return services;
    }
}
