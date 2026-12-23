using System.ComponentModel.DataAnnotations;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>DetachFromGoal</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>DetachFromGoalHandler</c> (local ADR 0085 §6, §7).</summary>
public static class DetachFromGoal
{
    /// <summary>Detaches an item from a goal; nothing on the item changes. Detaching what the
    /// goal does not hold changes nothing and is answered as
    /// <c>work.goal.detach-of-nothing-changes-nothing</c>, with nothing written.</summary>
    [ValidatableType]
    public sealed record Command(Guid GoalId, [Required] GoalItemDto Item);

    /// <summary>The goal as it stands once the item is detached.</summary>
    public sealed record Response(GoalDto Goal);
}
