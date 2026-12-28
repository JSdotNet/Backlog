using System.Text.Json.Nodes;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Factory.Sequencing;

/// <summary>
/// The rules a sequencer run moves by, one per ruled invariant of
/// <c>.devbook/domain/factory/domain.invariants.md#sequencer-run</c> (local ADR 0079) but the run's level,
/// which is <see cref="Autonomy.AutonomyLevels.ARunsLevelOnlyFalls"/>. Each is asked through
/// <see cref="Guard{T}.Check"/>, and the asker keeps its own answer or <see cref="SequencerRefusal"/>
/// code: no rule id reaches a caller.
/// </summary>
public static class SequencerRunRules
{
    /// <summary>Asked with what a caller reported and what the run takes there: the step it stands
    /// at, or the outcomes that step's block reports, a ship block's included.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-step-reported-out-of-turn-is-refused</remarks>
    public static readonly Guard<(string Reported, IReadOnlyCollection<string> Taken)> AStepOutOfTurnIsRefused =
        Rule.Guard<(string Reported, IReadOnlyCollection<string> Taken)>(
            "factory.sequencer-run.a-step-out-of-turn-is-refused",
            step => step.Taken.Contains(step.Reported, StringComparer.Ordinal),
            step => $"The run takes {string.Join(", ", step.Taken)}, not '{step.Reported}'.");

    /// <summary>Asked with the rounds a step has spent and its budget, before a hand-back spends
    /// one more.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-a-spent-budget-takes-the-blocks-first-outcome</remarks>
    public static readonly Guard<(int Spent, int Budget)> ASpentBudgetTakesTheFirstOutcome = Rule.Guard<(int Spent, int Budget)>(
        "factory.sequencer-run.a-spent-budget-takes-the-first-outcome",
        rounds => rounds.Spent < rounds.Budget,
        rounds => $"The {rounds.Budget} rounds are spent.");

    /// <summary>Asked with the fact a gate's condition reads — a branch or the change set — null
    /// when unknown. Only a fact it allows can pass the gate over.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-an-unknown-target-or-change-set-holds-a-gate</remarks>
    public static readonly Guard<object?> AnUnknownFactHoldsTheGate = Rule.Guard<object?>(
        "factory.sequencer-run.an-unknown-fact-holds-the-gate",
        fact => fact is not null,
        "The fact the gate's condition reads is unknown.");

    /// <summary>Asked with the condition of a Personal Validation gate that applies, and the run's
    /// branches and measured size. Only a change it allows passes the gate.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-only-a-measured-small-change-passes-personal-validation-into-the-default-branch</remarks>
    public static readonly Guard<(JsonObject? AppliesWhen, GateFacts Facts)> OnlyASmallChangePassesValidation =
        Rule.Guard<(JsonObject? AppliesWhen, GateFacts Facts)>(
            "factory.sequencer-run.only-a-small-change-passes-validation",
            change => SmallChange.Passes(change.AppliesWhen, change.Facts),
            _ => "The change is not a measured small one, so Personal Validation applies.");

    /// <summary>Asked with when a person answered and when the run reached the gate, null for a
    /// run that recorded no time.</summary>
    /// <remarks>Invariant: .devbook/domain/factory/domain.invariants.md#invariant-an-answer-from-before-the-gate-does-not-count</remarks>
    public static readonly Guard<(DateTimeOffset DecidedAt, DateTimeOffset? ReachedAt)> AnAnswerFromBeforeTheGateDoesNotCount =
        Rule.Guard<(DateTimeOffset DecidedAt, DateTimeOffset? ReachedAt)>(
            "factory.sequencer-run.an-answer-from-before-the-gate-does-not-count",
            answer => answer.ReachedAt is not { } reached || answer.DecidedAt >= reached,
            "The answer was given before the run reached the gate.");
}
