using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Goals.Services;

/// <summary>
/// Attaches an item to a goal, and holds the rule that spans goals: an item belongs to at
/// most one goal. A service because no single goal can see the others; which goal counts a
/// task held directly and through its plan is <see cref="GoalSummaries"/>'s.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/domain.goal.invariants.md#invariant-an-item-belongs-to-at-most-one-goal</remarks>
public static class GoalAssignment
{
    /// <summary>An item belongs to at most one goal: attaching one another goal holds is refused,
    /// naming that goal, unless the attach asks to move it. Checked against the goal that holds
    /// the item, or null when none does.</summary>
    public static readonly Guard<Goal?> ItemBelongsToOneGoal = Rule.Guard<Goal?>(
        "work.goal.item-belongs-to-one-goal",
        holder => holder is null,
        holder => $"Already in {holder?.Title}");

    /// <summary>The goal among <paramref name="all"/> that holds <paramref name="item"/>,
    /// or null.</summary>
    public static Goal? HolderOf(IEnumerable<Goal> all, GoalAttachment item)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(item);

        return all.FirstOrDefault(goal => goal.Holds(item));
    }

    /// <summary>The goal among <paramref name="all"/>, as a reader receives them, that holds
    /// <paramref name="item"/>, or null — by kind and identity, as <see cref="Goal.Holds"/> tells
    /// it, so a query answers it without loading a goal.</summary>
    public static GoalDto? HolderOf(IEnumerable<GoalDto> all, GoalAttachment item)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(item);

        return all.FirstOrDefault(goal => goal.Attachments.Any(attachment => AttachmentOf(attachment.Item, attachment.AttachedOn) is Ok<GoalAttachment>(var held) && held.Equals(item)));
    }

    /// <summary>The attachment a caller's item names, attached on <paramref name="attachedOn"/>,
    /// or why it names none.</summary>
    public static Result<GoalAttachment> AttachmentOf(GoalItemDto? item, DateOnly attachedOn)
    {
        ArgumentNullException.ThrowIfNull(item);
        return GoalAttachment.Of(item.Kind, item.PlanTag, item.TaskId, item.Repository, item.Number, attachedOn);
    }

    /// <summary>
    /// Attaches <paramref name="item"/> to <paramref name="target"/>. Refused, with nothing
    /// changed, when another goal among <paramref name="all"/> holds it
    /// (<c>work.goal.item-belongs-to-one-goal</c>, naming that goal) — unless
    /// <paramref name="move"/> is set, when it is detached from that goal first. Answers the new
    /// version of the target, and of the goal the item moved from, which the caller saves too.
    /// No goal it was given changes.
    /// </summary>
    public static Result<GoalAssigned> Assign(IReadOnlyList<Goal> all, Goal target, GoalAttachment item, bool move = false)
    {
        ArgumentNullException.ThrowIfNull(all);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(item);

        var holder = HolderOf(all.Where(goal => goal.Id != target.Id), item);

        if (ItemBelongsToOneGoal.Check(holder)) return Attached(movedFrom: null);
        if (!move) return GoalsErrors.ItemInOtherGoal(holder!.Title);

        // The holder was found by holding the item, so this detach always takes it out.
        return holder!.Detach(item) switch
        {
            Ok<Goal>(var detached) => Attached(detached),
            Failure failure => failure,
        };

        Result<GoalAssigned> Attached(Goal? movedFrom) =>
            target.Attach(item) switch
            {
                Ok<Goal>(var attached) => new GoalAssigned(attached, movedFrom),
                Failure failure => failure,
            };
    }
}

/// <summary>What an attach changed: the goal that now holds the item, and the goal it moved from,
/// or null — each its new version, to be saved.</summary>
/// <param name="Target">The goal the item was attached to.</param>
/// <param name="MovedFrom">The goal the item was detached from, or null when no other goal held it.</param>
public sealed record GoalAssigned(Goal Target, Goal? MovedFrom);
