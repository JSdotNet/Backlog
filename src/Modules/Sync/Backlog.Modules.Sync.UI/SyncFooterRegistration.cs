using Backlog.Modules.Sync.UI.Footer;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Sync.UI;

/// <summary>
/// Puts Sync's status phrase and its Sync activity window on the desktop footer band.
/// </summary>
/// <remarks>
/// Whether a host's footer carries it is the host's decision; the shell knows it only as the
/// <see cref="ShellFooterItem"/> this adds, and the component draws nothing on a head that
/// composes no sync loop. Spec: .devbook/architecture/05-building-block-view.md.
/// </remarks>
public static class SyncFooterRegistration
{
    /// <summary>The id the status phrase is registered under as a <see cref="ShellFooterItem"/>.</summary>
    public const string FooterItemId = "sync-status";

    public static IServiceCollection AddSyncFooter(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Once, however often this runs: footer items are many, one per id.
        if (!services.Any(descriptor => descriptor.ImplementationInstance is ShellFooterItem { Id: FooterItemId }))
        {
            services.AddSingleton(new ShellFooterItem(FooterItemId, typeof(SyncStatus)));
        }

        return services;
    }
}
