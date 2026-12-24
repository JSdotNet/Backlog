namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>RemoveDependency</c> use case's request, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>RemoveDependencyHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RemoveDependency
{
    /// <summary>Takes a dependency back out of the plan. Removing one that was never there is not
    /// an error; refused when the waiting node is unknown.</summary>
    public sealed record Command(Guid NodeId, Guid DependsOnId);
}
