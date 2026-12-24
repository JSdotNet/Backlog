namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>ListPendingAddressLookups</c> use case's request and answer, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>ListPendingAddressLookupsHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ListPendingAddressLookups
{
    /// <summary>The events whose address is Not looked up yet, in the order they were first saved: what the
    /// pass the person's first save of the map key starts sends to the geocoder, one at a time
    /// (<c>.devbook/domain/events/domain.md#address-lookup</c>). Placed and not-found addresses are left out.</summary>
    public sealed record Query();

    /// <summary>The events' ids, in the order they were first saved.</summary>
    public sealed record Response(IReadOnlyList<Guid> EventIds);
}
