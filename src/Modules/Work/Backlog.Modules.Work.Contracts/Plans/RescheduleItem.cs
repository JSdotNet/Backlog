using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Contracts.Plans;

/// <summary>The <c>RescheduleItem</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>RescheduleItemHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RescheduleItem
{
    /// <summary>
    /// Moves planned work in time, and to another lane when one is given: what a drag on the
    /// timeline becomes, proposed by the view and decided by the plan. Both days are inclusive.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/domain.plan.invariants.md#invariant-a-hand-move-hands-the-window-to-the-person</remarks>
    /// <param name="Lane">The lane it lands in, or null to leave it filed where it is, so moving
    /// something in time never silently refiles it.</param>
    [ValidatableType]
    public sealed record Command(
        Guid ItemId,
        DateOnly Start,
        [Rule<RescheduledItemDoesNotEndBeforeItStarts>] DateOnly End,
        string? Lane = null) : IRescheduleItemSpec;

    /// <summary>The item as it stands once moved.</summary>
    public sealed record Response(RoadmapItemDto Item);
}

/// <summary>
/// Asks <see cref="PlanFieldRules.AWindowDoesNotEndBeforeItStarts"/> about the window an item is
/// moved to.
/// </summary>
public sealed class RescheduledItemDoesNotEndBeforeItStarts : RuleAdapter<RescheduleItem.Command, (DateOnly Start, DateOnly End)>
{
    /// <inheritdoc />
    protected override Guard<(DateOnly Start, DateOnly End)> Guard => PlanFieldRules.AWindowDoesNotEndBeforeItStarts;

    /// <inheritdoc />
    protected override bool TryMap(RescheduleItem.Command model, out (DateOnly Start, DateOnly End) input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = (model.Start, model.End);
        return true;
    }
}
