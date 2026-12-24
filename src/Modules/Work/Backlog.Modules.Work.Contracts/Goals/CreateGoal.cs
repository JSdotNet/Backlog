using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Goals.Rules;
using JSdotNet.Domain.Rules;
using JSdotNet.Validation;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Work.Contracts.Goals;

/// <summary>The <c>CreateGoal</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>CreateGoalHandler</c> (local ADR 0085 §6, §7).</summary>
public static class CreateGoal
{
    /// <summary>Sets a new goal, holding nothing yet, with or without a due date
    /// (<c>.devbook/domain/work/features.goals.md#setting-a-goal</c>). Refused without a title
    /// (<c>work.goal.has-a-title</c>), or with an outcome of more than one line
    /// (<c>work.goal.outcome-is-one-line</c>).</summary>
    /// <param name="Outcome">One line, or null or blank for none.</param>
    /// <param name="DueDate">The due date, or null for none.</param>
    [ValidatableType]
    public sealed record Command(
        [Rule<GoalToCreateHasATitle>] string Title,
        [Rule<GoalToCreateOutcomeIsOneLine>] string? Outcome,
        DateOnly? DueDate);

    /// <summary>The goal as it was set.</summary>
    public sealed record Response(GoalDto Goal);
}

/// <summary>
/// Asks <see cref="GoalFieldRules.HasATitle"/> about the title a new goal is given.
/// </summary>
public sealed class GoalToCreateHasATitle : RuleAdapter<CreateGoal.Command, string?>
{
    /// <inheritdoc />
    protected override Guard<string?> Guard => GoalFieldRules.HasATitle;

    /// <inheritdoc />
    protected override bool TryMap(CreateGoal.Command model, out string? input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Title;
        return true;
    }
}

/// <summary>
/// Asks <see cref="GoalFieldRules.OutcomeIsOneLine"/> about the outcome a new goal is given, trimmed as the
/// goal keeps it. A blank one is no outcome, so there is nothing to judge.
/// </summary>
public sealed class GoalToCreateOutcomeIsOneLine : RuleAdapter<CreateGoal.Command, string>
{
    /// <inheritdoc />
    protected override Guard<string> Guard => GoalFieldRules.OutcomeIsOneLine;

    /// <inheritdoc />
    protected override bool TryMap(CreateGoal.Command model, out string input)
    {
        ArgumentNullException.ThrowIfNull(model);
        input = model.Outcome?.Trim() ?? string.Empty;
        return input.Length > 0;
    }
}
