namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>CountTasks</c> use case's request, published so the screens and the other modules
/// send it to the <c>IQueryHandler</c> they inject; its handler is the module's
/// <c>CountTasksHandler</c> (local ADR 0085 §6, §7).</summary>
public static class CountTasks
{
    /// <summary>How many live tasks the backlog holds.</summary>
    public sealed record Query;
}
