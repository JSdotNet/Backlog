using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>EditGoal</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>EditGoalHandler</c> (local ADR 0085 §6, §7).</summary>
public static class EditGoal
{
    /// <summary>Replaces a goal's title, outcome and due date, on the rules
    /// <see cref="CreateGoal"/> holds. What it holds is unchanged; refused for a goal that is not
    /// there (<c>work.goal_not_found</c>).</summary>
    /// <param name="Outcome">One line, or null or blank to clear it.</param>
    /// <param name="DueDate">The due date, or null to clear it.</param>
    public sealed record Command(Guid GoalId, string Title, string? Outcome, DateOnly? DueDate) : IEditGoalSpec;

    /// <summary>The goal as it stands once edited.</summary>
    public sealed record Response(GoalDto Goal);
}
