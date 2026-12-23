using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Events.Contracts;

/// <summary>The <c>SetEventCost</c> use case's request, published so the Events pane's state sends it to
/// the handler it injects; its handler is the module's <c>SetEventCostHandler</c> (local ADR 0085 §6, §7).</summary>
public static class SetEventCost
{
    /// <summary>Sets what going costs, or clears it with null.</summary>
    [ValidatableType]
    public sealed record Command(Guid Id, CostDto? Cost);
}
