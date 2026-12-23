namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>GetTask</c> use case's request, published so the screens and the other modules
/// send it to the <c>IQueryHandler</c> they inject; its handler is the module's
/// <c>GetTaskHandler</c> (local ADR 0085 §6, §7).</summary>
public static class GetTask
{
    /// <summary>One live task by its id, or null when there is none.</summary>
    public sealed record Query(Guid Id);
}
