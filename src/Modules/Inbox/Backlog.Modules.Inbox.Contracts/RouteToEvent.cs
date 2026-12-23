using Backlog.Modules.Inbox.Contracts.Services;

namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>RouteToEvent</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RouteToEventHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RouteToEvent
{
    /// <summary>Makes an item a Spotted knowledge event and records that it went
    /// there — To Event (<c>.devbook/domain/inbox/features.md#route-to-event</c>),
    /// <c>ItemTriaged</c> with the route set to Events, realised as a call on
    /// <see cref="IInboxEventTarget"/> rather than an event.</summary>
    public sealed record Command(Guid Id);

    /// <summary>An item routed To Event, and the event it became.</summary>
    public sealed record Response(Guid InboxItemId, Guid EventId);
}
