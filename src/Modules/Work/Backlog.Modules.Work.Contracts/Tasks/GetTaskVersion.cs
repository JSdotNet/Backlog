namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>GetTaskVersion</c> use case's request, published so the screens and the other modules
/// send it to the <c>IQueryHandler</c> they inject; its handler is the module's
/// <c>GetTaskVersionHandler</c> (local ADR 0085 §6, §7).</summary>
public static class GetTaskVersion
{
    /// <summary>The version the store holds of one live task — when it was last
    /// written — or null when there is none. The token a versioned write is pinned to
    /// (the <c>ExpectedUpdatedAt</c> of a task command).</summary>
    public sealed record Query(Guid Id);
}
