namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>ListImpediments</c> use case's request, published so the screens and the other modules
/// send it to the <c>IQueryHandler</c> they inject; its handler is the module's
/// <c>ListImpedimentsHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ListImpediments
{
    /// <summary>Every open impediment, and every one resolved from
    /// <paramref name="ResolvedFrom"/> to <paramref name="ResolvedTo"/>, both days included, in
    /// the order they were raised. Without a window, the open ones alone.</summary>
    public sealed record Query(DateOnly? ResolvedFrom = null, DateOnly? ResolvedTo = null);
}
