namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>EnsureDefaultOrganizer</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>EnsureDefaultOrganizerHandler</c> (local ADR 0085 §6, §7).</summary>
public static class EnsureDefaultOrganizer
{
    /// <summary>Seeds the starter organiser into a workspace that has none.</summary>
    public sealed record Command;
}
