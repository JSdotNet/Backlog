using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Factory.UnitTests.Sequencing;
using Backlog.Modules.Factory.UnitTests.Shipping;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Factory.UnitTests.Rules;

/// <summary>
/// At least one proving test per sequencer run rule (local ADR 0079 §4). Each <c>[ProofFact]</c> runs as written
/// and again with its rule knocked out, where it has to fail on an assertion. The id is the
/// invariant chapter's <c>rule:</c> in <c>.devbook/domain/factory/domain.invariants.md#sequencer-run</c>.
/// </summary>
public sealed class SequencerRunRuleProofs
{
    [ProofFact("factory.sequencer-run.a-runs-level-only-falls")]
    public void A_level_raised_since_the_start_does_not_reach_the_run() =>
        Assert.Equal(AutonomyLevel.Factory, AutonomyLevels.InFlight(pinned: AutonomyLevel.Factory, now: AutonomyLevel.Dark));

    [ProofFact("factory.sequencer-run.a-step-out-of-turn-is-refused")]
    public void A_step_reported_out_of_turn_or_with_an_outcome_its_block_does_not_report_is_refused() =>
        new LaneWalkerTests().A_step_reported_out_of_turn_or_with_an_outcome_its_block_does_not_report_is_refused();

    [ProofFact("factory.sequencer-run.a-spent-budget-takes-the-first-outcome")]
    public void A_spent_review_budget_goes_on_by_reviews_first_outcome_not_round_again() =>
        new LaneWalkerTests().A_spent_review_budget_goes_on_by_reviews_first_outcome_not_round_again();

    [ProofFact("factory.sequencer-run.an-unknown-fact-holds-the-gate")]
    public void An_unknown_target_or_default_branch_holds_the_gate() =>
        new GateConditionsTests().An_unknown_target_or_default_branch_holds_the_gate();

    [ProofFact("factory.sequencer-run.only-a-small-change-passes-validation")]
    public Task A_small_change_to_a_path_its_lane_does_not_list_holds_personal_validation() =>
        new FactorySequencingTests().A_small_change_to_a_path_its_lane_does_not_list_holds_personal_validation();

    [ProofFact("factory.sequencer-run.an-answer-from-before-the-gate-does-not-count")]
    public void An_answer_from_before_the_gate_is_no_answer()
    {
        var reached = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

        Assert.Null(FactorySequencing.PersonAnswer(new RunApproval("approved", null, reached.AddMinutes(-1), null, null), reached));
    }

    [ProofFact("factory.sequencer-run.a-step-out-of-turn-is-refused")]
    public void An_outcome_the_shared_start_does_not_report_is_refused()
    {
        var run = SequencerFixtures.Run(SequencerFixtures.DefaultLanes);

        Assert.Equal("sequencer.unknown_outcome", Assert.Throws<SequencerRefusal>(() => Complete(run, SequencerSteps.UpdateBase, "done")).Code);
    }

    [ProofFact("factory.sequencer-run.a-step-out-of-turn-is-refused")]
    public void An_outcome_a_lane_steps_block_does_not_report_is_refused()
    {
        var run = SequencerFixtures.Run(SequencerFixtures.DefaultLanes);
        Complete(run, SequencerSteps.UpdateBase, "updated");
        Complete(run, SequencerSteps.Scope, "scoped", kind: "feature");

        Assert.Equal("sequencer.unknown_outcome", Assert.Throws<SequencerRefusal>(() => Complete(run, "implement", "done")).Code);
    }

    [ProofFact("factory.sequencer-run.a-step-out-of-turn-is-refused")]
    public Task An_outcome_a_ship_block_does_not_report_is_refused() =>
        new ShipFlowTests().Complete_step_refuses_an_outcome_the_block_does_not_report();

    private static void Complete(SequencerRun run, string step, string outcome, string? kind = null) =>
        LaneWalker.Complete(run, LaneWalker.Parse(run.Configuration), step, outcome, kind, new GateFacts(run.TargetBranch, run.DefaultBranch, []), DateTimeOffset.UnixEpoch);
}
