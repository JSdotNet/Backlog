namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>GeocodeEventAddress</c> use case's request and answer, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>GeocodeEventAddressHandler</c> (local ADR 0085 §6, §7).</summary>
public static class GeocodeEventAddress
{
    /// <summary>Sends the event's address to the geocoder, and answers what it said, writing nothing: the address
    /// it holds when Not looked up yet, or with <paramref name="Retry"/> (Look up now) one not found too. Nothing
    /// is sent for a Placed address, an event with none, or an event that is gone. Only the address's four
    /// parts go out (local ADR 0101 §10). A geocoder that throws is no answer back: Not looked up yet.
    /// <c>RecordAddressLookup</c> keeps the answer.</summary>
    public sealed record Query(Guid Id, bool Retry);

    /// <summary>The address sent, or null when nothing was; the geocoder's answer as the lookup it leaves the
    /// address in; and the point, exactly when it placed it.</summary>
    public sealed record Response(AddressDto? Sent, AddressLookup Lookup, MapPointDto? Point);
}
