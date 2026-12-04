using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Events.DomainModels.Rules;

/// <summary>
/// The rule the <see cref="AttachmentRequest"/> enforces, from
/// <c>.devbook/domain/events/domain.invariants.md#attachment-request</c> (local ADR 0079). Its other
/// invariant, that a request never changes, is the type's shape rather than a check: it has no
/// mutator for a rule to guard.
/// </summary>
public static class AttachmentRequestRules
{
    /// <summary>An attachment request names exactly one knowledge event and one Inbox note.</summary>
    public static readonly Guard<(Guid EventId, Guid NoteId)> NamesOneEventAndOneNote =
        Rule.Guard<(Guid EventId, Guid NoteId)>(
            "events.attachment-request.names-one-event-and-one-note",
            request => request.EventId != Guid.Empty && request.NoteId != Guid.Empty,
            "An attachment request names one knowledge event and one Inbox note.");
}
