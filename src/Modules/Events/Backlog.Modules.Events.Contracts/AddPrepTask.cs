namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>AddPrepTask</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>AddPrepTaskHandler</c> (local ADR 0085 §6, §7).</summary>
public static class AddPrepTask
{
    /// <summary>Files a task with <paramref name="Title"/> alone, under the Brain scope, and links
    /// it as a prep task. A blank title is refused before anything is filed; a refused filing
    /// links nothing, and a link that cannot be saved files nothing (local ADR 0086 §5).</summary>
    public sealed record Command(Guid Id, string Title);
}
