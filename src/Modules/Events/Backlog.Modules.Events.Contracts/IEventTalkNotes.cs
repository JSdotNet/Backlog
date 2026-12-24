
namespace Backlog.Modules.Events.Contracts;

/// <summary>
/// The Inbox and the Brain, as Events may use them when an event is harvested (local ADR 0085 §3):
/// a Talk note leaves the Inbox for the Brain. Nothing written through it names the event; a host
/// without a Brain answers that every Talk note stays where it is.
/// </summary>
/// <remarks>Rule: .devbook/domain/events/requirements.md#requirement-harvested-files-the-talk-notes-into-the-brain</remarks>
public interface IEventTalkNotes
{
    /// <summary>Writes the Inbox note <paramref name="noteId"/> as a new note in the Brain's inbox
    /// area, its title and body as the Inbox holds them, and answers the new note's path from
    /// the Brain's root and its title. Null when nothing was written: no Brain set, a Brain that
    /// refuses the note, or no such note in the Inbox. Never throws for any of those; a Brain folder
    /// that still cannot be written after the write was tried again throws.</summary>
    Task<EventBrainNoteDto?> FileIntoBrainAsync(Guid noteId, CancellationToken cancellationToken = default);

    /// <summary>Archives the Inbox note <paramref name="noteId"/>, once its words are in the
    /// Brain. A note already archived, routed or gone is refused, and nothing changes.</summary>
    Task<Result> ArchiveAsync(Guid noteId, CancellationToken cancellationToken = default);
}
