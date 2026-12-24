namespace Backlog.Modules.Inbox.Contracts;

/// <summary>
/// What a desktop edit asks of a note: its title and its body, both replaced as one change. The
/// command that carries the edit implements it, so the note takes the command itself and nothing
/// is unpacked between them.
/// </summary>
/// <remarks>Decision: local ADR 0085 §7; rule: .devbook/domain/inbox/features.md#notes-on-the-desktop</remarks>
public interface IEditNoteSpec
{
    /// <summary>The new title, kept on one line; a blank one is refused before the note is asked.</summary>
    string Title { get; }

    /// <summary>The new body as written, or null for an empty one.</summary>
    string? BodyMd { get; }
}
