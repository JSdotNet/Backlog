namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>RelinkBrainNote</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>RelinkBrainNoteHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RelinkBrainNote
{
    /// <summary>Points the link at <paramref name="OldPath"/> to the note at
    /// <paramref name="NewPath"/>, in one save: how a missing note is linked again.</summary>
    public sealed record Command(Guid Id, string OldPath, string NewPath, string? Title = null);
}
