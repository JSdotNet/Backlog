namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>GetImpediment</c> use case's request, published so the screens and the other modules
/// send it to the <c>IQueryHandler</c> they inject; its handler is the module's
/// <c>GetImpedimentHandler</c> (local ADR 0085 §6, §7).</summary>
public static class GetImpediment
{
    /// <summary>One impediment by its id; refused for one that is not there
    /// (<c>work.impediment_not_found</c>).</summary>
    public sealed record Query(Guid ImpedimentId);
}
