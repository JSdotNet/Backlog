namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// The Meetings collection over the Brain folder
/// (<c>.devbook/domain/brain/features.md#meetings</c>, local ADR 0076 §3): every
/// <c>meeting-note</c> wherever it is filed, and the one note <b>New meeting</b>
/// writes. It changes no other file.
/// <para>
/// A Brain that is not set up, or a file that cannot be written, is answered as a
/// refusal in words, never thrown.
/// </para>
/// </summary>
public interface IBrainMeetings
{
    /// <summary>Every meeting note in the Brain, the hidden ones — under a deeper
    /// ignored folder such as <c>archive/processed</c> — marked
    /// <see cref="BrainMeeting.Hidden"/>. None from a top folder
    /// <c>CONVENTIONS.md</c> ignores, such as <c>_templates</c>. Empty while the
    /// Brain is not set up.</summary>
    Task<IReadOnlyList<BrainMeeting>> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes a new meeting note <c>meeting YYYY-MM-DD.md</c> into the
    /// inbox area — in the subfolder named after the customer's slug when there is
    /// one — from the Brain's <c>_templates/meeting-note.md</c>, else the shipped
    /// template. Never overwrites: a name that is taken gets the next free one,
    /// <c>meeting YYYY-MM-DD-2.md</c>.</summary>
    Task<BrainNoteWrite> AddAsync(BrainMeetingDraft draft, CancellationToken cancellationToken = default);
}
