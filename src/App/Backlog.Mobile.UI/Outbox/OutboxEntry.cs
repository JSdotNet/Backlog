namespace Backlog.Mobile.UI.Outbox;

/// <summary>
/// One thing the phone has promised to send and has not yet been told arrived.
/// <paramref name="Kind"/> names which <see cref="IOutboxKind"/> sends it, and
/// <paramref name="PayloadJson"/> is whatever that kind wrote; the outbox never reads it.
/// </summary>
/// <param name="Id">Minted once, before the first attempt, and sent on every retry.</param>
/// <param name="Attempts">Failed attempts so far; parked at <see cref="DeviceOutbox.MaxAttempts"/>.</param>
/// <param name="LastError">What the last failed attempt said, for the person.</param>
/// <param name="Refused">The service will answer the same way again; set aside, not holding up the queue.</param>
public sealed record OutboxEntry(
    Guid Id,
    string Kind,
    string PayloadJson,
    int Attempts,
    string? LastError,
    DateTimeOffset CreatedAt,
    bool Refused = false)
{
    /// <summary>Waiting for a tap: refused, or tried as often as the outbox tries
    /// on its own.</summary>
    public bool IsParked => Refused || Attempts >= DeviceOutbox.MaxAttempts;
}
