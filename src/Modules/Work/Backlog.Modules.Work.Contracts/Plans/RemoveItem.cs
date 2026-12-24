namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>RemoveItem</c> use case's request, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>RemoveItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RemoveItem
{
    /// <summary>Takes planned work off the plan, along with every dependency that pointed at it.
    /// Refused for an unknown item.</summary>
    public sealed record Command(Guid ItemId);
}
