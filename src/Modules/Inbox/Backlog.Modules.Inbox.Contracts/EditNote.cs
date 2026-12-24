namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>EditNote</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>EditNoteHandler</c> (local ADR 0085 §6, §7).</summary>
public static class EditNote
{
    /// <summary>Changes a note's title and body on the desktop
    /// (<c>.devbook/domain/inbox/features.md#notes-on-the-desktop</c>). The edit is
    /// stamped now and reaches the phone on the next push.</summary>
    public sealed record Command(Guid Id, string Title, string? BodyMd) : IEditNoteSpec;
}
