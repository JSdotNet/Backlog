namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>LinkBrainNote</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>LinkBrainNoteHandler</c> (local ADR 0085 §6, §7).</summary>
public static class LinkBrainNote
{
    /// <summary>Links a Brain note by its path from the Brain's root. A note linked already
    /// changes nothing. The title is the note's own when the Brain has it, else
    /// <paramref name="Title"/>, else the file name.</summary>
    public sealed record Command(Guid Id, string Path, string? Title = null);
}
