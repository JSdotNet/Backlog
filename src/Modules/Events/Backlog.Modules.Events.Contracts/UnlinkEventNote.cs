namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>UnlinkEventNote</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>UnlinkEventNoteHandler</c> (local ADR 0085 §6, §7).</summary>
public static class UnlinkEventNote
{
    /// <summary>Removes a note link; one the event does not hold changes nothing.</summary>
    public sealed record Command(Guid Id, NoteLinkKind Kind, string Reference);
}
