using System.ComponentModel.DataAnnotations;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>AttachToGoal</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>AttachToGoalHandler</c> (local ADR 0085 §6, §7).</summary>
public static class AttachToGoal
{
    /// <summary>
    /// Attaches a plan, a task or a pull request to a goal
    /// (<c>.devbook/domain/work/features.goals.md#attaching-work-to-a-goal</c>). Attaching what the
    /// goal holds already changes nothing. An item another goal holds is refused, naming that goal
    /// (<c>work.goal.item-belongs-to-one-goal</c>), unless <paramref name="MoveFromOtherGoal"/> is
    /// set — then it leaves that goal and joins this one in the same change, so it is never in two.
    /// </summary>
    [ValidatableType]
    public sealed record Command(Guid GoalId, [Required] GoalItemDto Item, bool MoveFromOtherGoal = false);

    /// <summary>The goal as it stands once the item is attached.</summary>
    public sealed record Response(GoalDto Goal);
}
