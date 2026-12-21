namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>ListTasks</c> use case's request, published so the screens and the other modules
/// send it to the <c>IQueryHandler</c> they inject; its handler is the module's
/// <c>ListTasksHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ListTasks
{
    /// <summary>Every task in the backlog, in rank order.</summary>
    public sealed record Query;
}
