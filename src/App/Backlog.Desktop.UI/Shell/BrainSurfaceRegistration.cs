using Backlog.Modules.Devbook.UI;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// Puts the Brain in the shell as a <see cref="ShellSurface"/> of its own: the Devbook pane
/// fixed to the Brain, in one window, never the main window's screen. The shell's
/// registration, because neither the Devbook nor the Brain may name the other's surface.
/// Safe to call twice: a second call adds nothing.
/// </summary>
/// <remarks>Decision: local ADR 0098 §2, §3 and §6</remarks>
public static class BrainSurfaceRegistration
{
    /// <summary>The Brain's id in the surface catalog.</summary>
    public const string SurfaceId = "brain";

    /// <summary>Its place among the takeovers, after the Devbook.</summary>
    public const int Order = 21;

    public static IServiceCollection AddBrainSurface(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(ShellSurface)
                && descriptor.ImplementationInstance is ShellSurface { Id: SurfaceId }))
        {
            return services;
        }

        services.AddSingleton(new ShellSurface(
            SurfaceId,
            BrainScope.Name,
            ShellSurfaceGroup.Takeover,
            Order,
            typeof(BrainSurface),
            QueryKeys: [DevbookSurfaceQuery.Chapter])
        {
            Window = new ShellSurfaceWindow(Single: true, RepositoryChips: false, ShowInMainWindow: false, Served: true),
        });

        // The Devbook on the Brain, before the Brain had a window of its own (local ADR 0098 §4).
        services.AddSingleton(new OlderSurfaceId(DevbookSurfaceQuery.SurfaceId, SurfaceId, new Dictionary<string, string>(StringComparer.Ordinal))
        {
            Asked = new Dictionary<string, string>(StringComparer.Ordinal) { [DevbookSurfaceQuery.Scope] = DevbookSurfaceQuery.Brain },
        });

        return services;
    }
}
