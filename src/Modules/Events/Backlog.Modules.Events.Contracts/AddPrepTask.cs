using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>AddPrepTask</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>AddPrepTaskHandler</c> (local ADR 0085 §6, §7).</summary>
public static class AddPrepTask
{
    /// <summary>Files a task with <paramref name="Title"/> alone, under the Brain scope, and links
    /// it as a prep task. A blank title is refused before anything is filed; a refused filing
    /// links nothing.</summary>
    [OutsideUnitOfWork("Files the task through the Tasks port, in a store of its own, before the link is saved.")]
    public sealed record Command(Guid Id, string Title);
}
