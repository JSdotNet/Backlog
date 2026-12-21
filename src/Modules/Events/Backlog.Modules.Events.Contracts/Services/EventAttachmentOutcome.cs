namespace Backlog.Modules.Events.Contracts.Services;

/// <summary>What applying one <c>event-attachment-request</c> the phone wrote did: one Talk note to attach
/// to one knowledge event (<c>.devbook/domain/events/features.md#attach-a-talk-note</c>, local ADR 0101 §3).
/// Events' answer to the sync exchange, its <c>Sync/</c>, sends the module's <c>ApplyAttachmentRequest</c>
/// and maps this to the exchange's outcome.</summary>
public enum EventAttachmentOutcome
{
    /// <summary>The event gained the Talk Note Link and was saved.</summary>
    Attached,

    /// <summary>The event already links the note. Nothing was written: a second desktop, or a
    /// second tap, applying the same request does no harm.</summary>
    AlreadyAttached,

    /// <summary>The request does not name both an event and a note
    /// (<c>events.attachment-request.names-one-event-and-one-note</c>). Nothing was written, and asking again will not
    /// change that.</summary>
    Incomplete,

    /// <summary>This device holds no event by that id — not yet, or the Events area keeps none
    /// here. Nothing was written.</summary>
    UnknownEvent,

    /// <summary>This device holds the event removed. Nothing was written, and asking again will
    /// not change that, so the request is retired unapplied.</summary>
    RemovedEvent,
}
