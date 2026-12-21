using global::Backlog.Modules.Events.Contracts;
using global::Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Events.UI;

/// <summary>
/// Puts the Events pane in the shell as a takeover-group <see cref="ShellSurface"/>
/// (local ADR 0098 §2), offered behind <see cref="EventsFeatures.Events"/> (local ADR 0101 §6),
/// so with the area off nothing of it shows. It accepts <see cref="EventKey"/>, the event to
/// open on (§6). The pane reads and writes through the window's <see cref="EventsDesktopState"/>, over
/// the handlers <c>AddEventsModule()</c> registers (<see cref="EventsDesktopHandlers"/>). Safe to call twice.
/// </summary>
public static class EventsSurfaceRegistration
{
    /// <summary>The pane's id: what a route, a tool and a link name.</summary>
    public const string SurfaceId = "events";

    /// <summary>The query key naming the event the pane opens on.</summary>
    public const string EventKey = "event";

    /// <summary>The pane's place among the takeovers: after the Devbook (20), before
    /// Sessions (30), where the header draws it.</summary>
    public const int Order = 25;

    public static IServiceCollection AddEventsSurface(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // One map view per window, kept while the window is open: shown or hidden, its height
        // and its view last the session and are never stored (features.md#events-map).
        services.TryAddScoped<EventsMapView>();

        // One state per window: its own saves told apart from those made elsewhere, its locks and its
        // address lookups. Scoped, over the window's handlers, as the task target they hold is.
        services.TryAddScoped(EventsDesktopHandlers.From);
        services.TryAddScoped<EventsDesktopState>();

        if (services.Any(descriptor => descriptor.ServiceType == typeof(ShellSurface)
                && descriptor.ImplementationInstance is ShellSurface { Id: SurfaceId }))
        {
            return services;
        }

        services.AddSingleton(new ShellSurface(
            SurfaceId,
            "Events",
            ShellSurfaceGroup.Takeover,
            Order,
            typeof(EventsSurface),
            EventsFeatures.Events,
            [EventKey]));

        return services;
    }
}
