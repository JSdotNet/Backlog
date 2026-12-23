using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Work.UnitTests.Plans.Rules;

/// <summary>
/// The proving test for the plan invariant the keep-up projection's completion rule enforces
/// (<c>.devbook/domain/work/domain.plan.invariants.md</c>, local ADR 0079): it runs with the rule
/// on and again knocked out, and passes only when the knockout turns it red. It is the test the
/// chapter already names, run on a fresh instance of its own class.
/// </summary>
public sealed class RoadmapCompletionRuleProofs
{
    [ProofFact("work.plan.what-waits-on-a-completion-by-hand-waits-until-its-day")]
    public void What_waits_on_an_item_completed_by_hand_is_released_on_its_completion_day() =>
        new RoadmapItemCompletionTests().WhatWaitsOnAnItemCompletedByHand_IsReleasedWhenItWasCompleted_NotWhenItsWindowEnds();
}
