using Backlog.Mobile.UI.Outbox;

namespace Backlog.Mobile.UI.Components.Events;

/// <summary>
/// What a screen says of a request to attach a note to an event
/// (<c>.devbook/domain/events/features.md#attach-a-talk-note</c>), and the outbox entry a
/// "Try again" restarts once the outbox has parked it. The Events page, where a note is
/// attached, and the note editor, which shows the event its note belongs to, word a request
/// the same way: only the names they give the note and the event differ.
/// </summary>
/// <param name="Message">The sentence shown.</param>
/// <param name="RetryId">The parked outbox entry "Try again" sends again; null when there is none to try.</param>
public sealed record AttachmentStanding(string Message, Guid? RetryId)
{
    /// <summary>
    /// A request still on the phone: waiting to send while the outbox holds it, with the reason
    /// and a way to try again once the outbox has parked it, with the reason once the service
    /// refused it — which only a new request answers.
    /// </summary>
    /// <param name="entry">The outbox entry carrying the request.</param>
    /// <param name="note">How the sentence names the note, such as "this note" or its title.</param>
    /// <param name="eventTitle">The event's title.</param>
    public static AttachmentStanding Waiting(OutboxEntry entry, string note, string eventTitle)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return entry switch
        {
            { Refused: true } => new($"{eventTitle} could not take {note}: {entry.LastError} Attaching it again sends a new request.", null),
            { IsParked: true } => new($"Not sent yet: {note} will be attached to {eventTitle}. {entry.LastError}", entry.Id),
            _ => new($"Waiting to send: {note} will be attached to {eventTitle}.", null),
        };
    }

    /// <summary>A request that has left the phone, which the event does not list until a desktop
    /// has applied it and pushed the event back.</summary>
    public static AttachmentStanding Sent(string note, string eventTitle) =>
        new($"Sent. {eventTitle} lists {note} once a desktop has applied it.", null);
}
