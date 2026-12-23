using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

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
    [ValidatableType]
    public sealed record Command(
        Guid GoalId,
        [Rule<EditedGoalHasATitle>] string Title,
        [Rule<EditedGoalOutcomeIsOneLine>] string? Outcome,
        DateOnly? DueDate) : IEditGoalSpec;

    /// <summary>The goal as it stands once edited.</summary>
    public sealed record Response(GoalDto Goal);
}

/// <summary>
/// Asks <see cref="GoalFieldRules.HasATitle"/> about the title an edit gives.
/// </summary>
public sealed class EditedGoalHasATitle : RuleAdapter<EditGoal.Command, string?>
{
    /// <inheritdoc />
    protected override Guard<string?> Guard => GoalFieldRules.HasATitle;

    /// <inheritdoc />
    protected override bool TryMap(EditGoal.Command model, out string? input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Title;
        return true;
    }
}

/// <summary>
/// Asks <see cref="GoalFieldRules.OutcomeIsOneLine"/> about the outcome an edit gives, trimmed as the
/// goal keeps it. A blank one is no outcome, so there is nothing to judge.
/// </summary>
public sealed class EditedGoalOutcomeIsOneLine : RuleAdapter<EditGoal.Command, string>
{
    /// <inheritdoc />
    protected override Guard<string> Guard => GoalFieldRules.OutcomeIsOneLine;

    /// <inheritdoc />
    protected override bool TryMap(EditGoal.Command model, out string input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Outcome?.Trim() ?? string.Empty;
        return input.Length > 0;
    }
}
