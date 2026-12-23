namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>RecordAddressLookup</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>RecordAddressLookupHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RecordAddressLookup
{
    /// <summary>Keeps what the geocoder answered for <paramref name="Address"/> on the event, loaded again: the call
    /// waited on the network, and a change saved elsewhere meanwhile is kept. The event decides whether
    /// the answer still applies — not to an address changed meanwhile, nor one it would move back — and a
    /// save is made only when it did. An event that is gone keeps nothing.</summary>
    public sealed record Command(Guid Id, AddressDto Address, AddressLookup Lookup, MapPointDto? Point);
}
