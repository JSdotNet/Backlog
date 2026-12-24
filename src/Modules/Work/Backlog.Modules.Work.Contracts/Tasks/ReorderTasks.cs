namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>ReorderTasks</c> use case's request, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>ReorderTasksHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ReorderTasks
{
    /// <summary>Writes a new hand-made ranking: position in the list becomes the
    /// entry's order.</summary>
    public sealed record Command(IReadOnlyList<Guid> IdsInOrder);
}
