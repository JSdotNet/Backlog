namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>SetEventLink</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>SetEventLinkHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetEventLink
{
    /// <summary>Sets the edition's page, trimmed; a blank one clears it.</summary>
    public sealed record Command(Guid Id, string? Link);
}
