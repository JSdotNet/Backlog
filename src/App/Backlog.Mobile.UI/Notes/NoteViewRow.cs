using Backlog.Modules.Sync.Contracts.DataTransferObjects;

namespace Backlog.Mobile.UI.Notes;

/// <summary>
/// One note as the phone last heard of it: the replica's document, the stamps it
/// is ordered by, and nothing the phone worked out for itself — the
/// <c>note_view</c> row of <c>.devbook/architecture/06-runtime-view.md#mobile-note-sync</c>.
/// </summary>
/// <param name="UpdatedAt">The note's own last-write-wins stamp.</param>
/// <param name="DeletedAt">Set on a tombstone; the row is kept, hidden, so an older copy cannot bring it back.</param>
/// <param name="ServerTimestamp">The replica's stamp, breaking a tie on <paramref name="UpdatedAt"/>;
/// zero on a note this phone wrote and has not pulled back yet.</param>
/// <param name="Note">The document, kept whole so a field this build does not know survives an edit.</param>
public sealed record NoteViewRow(
    Guid Id,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? DeletedAt,
    long ServerTimestamp,
    TaskPayload Note)
{
    public string Title => Note.Title;

    /// <summary>The Markdown body; empty for a note with none.</summary>
    public string Body => Note.ContentMd;

    public IReadOnlyList<AttachmentMetadata> Attachments => Note.Attachments ?? [];

    /// <summary>A meeting rather than a plain note: its document names the meeting
    /// kind. Fixed when the item is created; an edit or a recording never changes it.</summary>
    public bool IsMeeting => string.Equals(Note.NoteKind, NoteFold.MeetingKind, StringComparison.Ordinal);

    /// <summary>A day's journal rather than a note: its document names the journal kind
    /// (local ADR 0092 §15). Fixed when the item is created.</summary>
    public bool IsJournal => string.Equals(Note.NoteKind, NoteFold.JournalKind, StringComparison.Ordinal);

    /// <summary>Gone from the phone's list: the desktop archived or deleted it.</summary>
    public bool IsHidden => DeletedAt is not null;
}
