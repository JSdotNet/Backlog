using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Inbox.UI;

/// <summary>
/// Puts the Inbox in the shell as a takeover-group <see cref="ShellSurface"/> (local
/// ADR 0043 §1), offered wherever it is registered: it carries no feature key, the
/// <c>inbox-pane</c> flag that gated it while it was built being retired. Escape does
/// not close it: the Inbox's own keys use
/// Escape to leave triage. On the precedent of <c>AddDevbookSurface</c>; safe to call
/// twice.
/// </summary>
public static class InboxSurfaceRegistration
{
    /// <summary>The Inbox surface's id: what a route, a tool and a link name.</summary>
    public const string SurfaceId = "inbox";

    /// <summary>The Inbox's place among the takeovers: first, as it leads the header.</summary>
    public const int Order = 10;

    /// <summary>The query key a jump opens one item by, its id: how an event's Talk note
    /// opens (<c>.devbook/domain/events/features.md#linking-notes</c>).</summary>
    public const string ItemKey = "item";

    public static IServiceCollection AddInboxSurface(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(ShellSurface)
                && descriptor.ImplementationInstance is ShellSurface { Id: SurfaceId }))
        {
            return services;
        }

        services.AddSingleton(new ShellSurface(
            SurfaceId,
            "Inbox",
            ShellSurfaceGroup.Takeover,
            Order,
            typeof(InboxSurface),
            FeatureKey: null,
            QueryKeys: [ItemKey],
            EscapeCloses: false));

        return services;
    }
}
