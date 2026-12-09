using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Work.Goals.DomainModels.Rules;

/// <summary>
/// The rules the <see cref="Goal"/> enforces, one per invariant of
/// <c>.devbook/domain/work/domain.goal.invariants.md#goal</c> that the aggregate holds (local ADR 0079).
/// Each id is the chapter's <c>rule:</c> and the <c>[ProofFact]</c> that proves it; the rule a
/// <see cref="GoalAttachment"/> holds is declared on that type, and the rule across goals on
/// <see cref="Services.GoalAssignment"/>.
/// <para>
/// A refusal answers through <see cref="Abstractions.Goals.GoalsErrors"/> with the rule's id as
/// its code, and the error type and message the module has always published: the MCP tools and
/// the skills that call them match on the id.
/// </para>
/// </summary>
public static class GoalRules
{
    /// <summary>A goal's title is not blank.</summary>
    public static readonly Guard<string?> HasATitle = Rule.Guard<string?>(
        "work.goal.has-a-title",
        title => !string.IsNullOrWhiteSpace(title),
        "A goal needs a title.");

    /// <summary>A goal's outcome holds no line break.</summary>
    public static readonly Guard<string> OutcomeIsOneLine = Rule.Guard<string>(
        "work.goal.outcome-is-one-line",
        outcome => outcome.AsSpan().IndexOfAny('\r', '\n') < 0,
        "A goal's outcome is one line.");

    /// <summary>A goal holds at most one attachment of the same kind and identity: attaching it
    /// again changes nothing.</summary>
    public static readonly Guard<(Goal Goal, GoalAttachment Item)> ItemAttachedOnce =
        Rule.Guard<(Goal Goal, GoalAttachment Item)>(
            "work.goal.item-attached-once",
            attach => !attach.Goal.Holds(attach.Item),
            attach => $"{attach.Goal.Title} holds {attach.Item} already.");

    /// <summary>Detaching an item the goal does not hold changes nothing. Checked against
    /// whether the goal holds it.</summary>
    public static readonly Guard<bool> DetachOfNothingChangesNothing = Rule.Guard<bool>(
        "work.goal.detach-of-nothing-changes-nothing",
        held => held,
        "The goal does not hold that item, so nothing changed.");
}
