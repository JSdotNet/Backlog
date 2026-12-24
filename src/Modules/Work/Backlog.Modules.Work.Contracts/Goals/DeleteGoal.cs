namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>DeleteGoal</c> use case's request, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>DeleteGoalHandler</c> (local ADR 0085 §6, §7).</summary>
public static class DeleteGoal
{
    /// <summary>Deletes a goal and its attachments. The plans, tasks and pull requests it held
    /// are unchanged and belong to no goal from then on
    /// (<c>.devbook/domain/work/requirements.goals.md#requirement-deleting-a-goal-leaves-its-work-unchanged</c>).
    /// Refused for a goal that is not there (<c>work.goal_not_found</c>).</summary>
    public sealed record Command(Guid GoalId);
}
