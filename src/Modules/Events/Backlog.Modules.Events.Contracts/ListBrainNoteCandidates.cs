namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>ListBrainNoteCandidates</c> use case's request and answer, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>ListBrainNoteCandidatesHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ListBrainNoteCandidates
{
    /// <summary>The Brain notes the note picker offers.</summary>
    public sealed record Query();

    /// <summary>The notes, as the Brain offers them.</summary>
    public sealed record Response(IReadOnlyList<EventBrainNoteDto> Notes);
}
