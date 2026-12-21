namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>RemoveMilestone</c> use case's request, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>RemoveMilestoneHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RemoveMilestone
{
    /// <summary>Takes a date off the plan, along with every dependency that waited on it. Refused
    /// for an unknown milestone.</summary>
    public sealed record Command(Guid MilestoneId);
}
