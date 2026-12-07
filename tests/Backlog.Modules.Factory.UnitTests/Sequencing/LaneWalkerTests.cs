using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// The walk of devbook's engine contract (<b>The Sequencer</b>) over a pinned configuration: the
/// shared start, the lane Scope's kind picks, a step's <c>when</c>, <c>together</c>, the budget
/// that sends a spent loop to the next gate, the gates a condition passes over — recorded with
/// why — and a gate's outcome held to the answer it was given.
/// </summary>
public sealed class LaneWalkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static GateFacts Facts(SequencerRun run, params string[] changed) =>
        new(run.TargetBranch, run.DefaultBranch, changed);

    private static (SequencerRun Run, JsonObject Configuration) Scoped(string configuration, string kind, string? target = "plan/factory", params string[] changed)
    {
        var run = SequencerFixtures.Run(configuration, target);
        var parsed = LaneWalker.Parse(configuration);

        LaneWalker.Complete(run, parsed, SequencerSteps.UpdateBase, "updated", null, Facts(run, changed), Now);
        LaneWalker.Complete(run, parsed, SequencerSteps.Scope, "scoped", kind, Facts(run, changed), Now);
        return (run, parsed);
    }

    [Fact]
    public void A_new_run_stands_at_update_base_then_scope()
    {
        var run = SequencerFixtures.Run(SequencerFixtures.DefaultLanes);
        var configuration = LaneWalker.Parse(SequencerFixtures.DefaultLanes);

        Assert.Equal("update-base", LaneWalker.Describe(run, configuration)["step"]!.GetValue<string>());
        Assert.Equal("phase-update-base", LaneWalker.Describe(run, configuration)["phase"]!.GetValue<string>());

        LaneWalker.Complete(run, configuration, "update-base", "updated", null, Facts(run), Now);

        Assert.Equal("scope", run.Current);
        Assert.Null(run.Lane);
    }

    [Theory]
    [InlineData("feature", "feature", "implement")]
    [InlineData("create", "feature", "plan")]
    [InlineData("defect", "bug", "implement")]
    [InlineData("arc42", "spec", "drafting")]
    public void Scope_picks_the_lane_that_claims_the_kind_and_skips_a_step_whose_when_does_not_hold(string kind, string lane, string first)
    {
        var (run, _) = Scoped(SequencerFixtures.DefaultLanes, kind);

        Assert.Equal(lane, run.Lane);
        Assert.Equal(kind, run.Kind);
        Assert.Equal(first, run.Current);
    }

    [Fact]
    public void Scope_without_a_kind_or_with_one_no_lane_claims_is_refused()
    {
        var run = SequencerFixtures.Run(SequencerFixtures.DefaultLanes);
        var configuration = LaneWalker.Parse(SequencerFixtures.DefaultLanes);
        LaneWalker.Complete(run, configuration, "update-base", "updated", null, Facts(run), Now);

        Assert.Equal("sequencer.kind_unknown", Assert.Throws<SequencerRefusal>(() =>
            LaneWalker.Complete(run, configuration, "scope", "scoped", null, Facts(run), Now)).Code);
        Assert.Equal("sequencer.kind_unclaimed", Assert.Throws<SequencerRefusal>(() =>
            LaneWalker.Complete(run, configuration, "scope", "scoped", "poetry", Facts(run), Now)).Code);
        Assert.Equal("scope", run.Current);
    }

    [Fact]
    public void A_step_reported_out_of_turn_or_with_an_outcome_its_block_does_not_report_is_refused()
    {
        var (run, configuration) = Scoped(SequencerFixtures.DefaultLanes, "feature");

        Assert.Equal("sequencer.wrong_step", Assert.Throws<SequencerRefusal>(() =>
            LaneWalker.Complete(run, configuration, "review", "clean", null, Facts(run), Now)).Code);
        Assert.Equal("sequencer.unknown_outcome", Assert.Throws<SequencerRefusal>(() =>
            LaneWalker.Complete(run, configuration, "implement", "done", null, Facts(run), Now)).Code);
        Assert.Equal("implement", run.Current);
    }

    [Fact]
    public void Blocked_keeps_the_run_where_it_stands()
    {
        var (run, configuration) = Scoped(SequencerFixtures.DefaultLanes, "feature");

        LaneWalker.Complete(run, configuration, "implement", "blocked", null, Facts(run), Now);

        Assert.Equal("implement", run.Current);
    }

    [Fact]
    public void A_conditional_gate_whose_target_does_not_match_is_passed_over_and_recorded_with_why()
    {
        var (run, _) = Scoped(SequencerFixtures.EveryField, "feature", target: "plan/factory");

        var skipped = Assert.Single(run.Skipped);
        Assert.Equal("spec-approval", skipped.Step);
        Assert.Equal("approval", skipped.Gate);
        Assert.Equal("target: default-branch", skipped.Condition);
        Assert.Contains("plan/factory", skipped.Reason, StringComparison.Ordinal);
        Assert.Contains("main", skipped.Reason, StringComparison.Ordinal);

        // spec-approval's approve edge leads to plan, whose when skips it for a feature.
        Assert.Equal("implement", run.Current);
    }

    [Fact]
    public void A_conditional_gate_whose_target_matches_holds_the_run()
    {
        var (run, configuration) = Scoped(SequencerFixtures.EveryField, "feature", target: "main");

        Assert.Empty(run.Skipped);
        Assert.Equal("spec-approval", run.Current);
        Assert.Equal(Now, run.GateReachedAt);
        Assert.Equal("approval", LaneWalker.Describe(run, configuration)["gate"]!["kind"]!.GetValue<string>());
    }

    [Fact]
    public void A_gate_with_an_unknown_target_branch_holds_rather_than_passing()
    {
        var (run, _) = Scoped(SequencerFixtures.EveryField, "feature", target: null);

        Assert.Empty(run.Skipped);
        Assert.Equal("spec-approval", run.Current);
    }

    [Fact]
    public void Together_hands_implement_and_review_out_as_one_step_and_waits_for_reviews_outcome()
    {
        var (run, configuration) = Scoped(SequencerFixtures.EveryField, "feature");

        var described = LaneWalker.Describe(run, configuration);
        var together = Assert.IsType<JsonArray>(described["together"]);
        Assert.Equal(["implement", "review"], together.Select(step => step!["step"]!.GetValue<string>()));
        Assert.Equal("csharp-coding:coding", together[0]!["fields"]!["agent"]!.GetValue<string>());
        Assert.Equal(3, together[1]!["budgetLeft"]!.GetValue<int>());

        LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
        Assert.Equal("review", run.Current);

        LaneWalker.Complete(run, configuration, "review", "clean", null, Facts(run), Now);
        Assert.Equal("build-test", run.Current);
    }

    [Fact]
    public void A_spent_review_budget_sends_the_run_to_the_next_gate_not_round_again()
    {
        var (run, configuration) = Scoped(SequencerFixtures.DefaultLanes, "feature");

        for (var round = 1; round <= 3; round++)
        {
            LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
            LaneWalker.Complete(run, configuration, "review", "blockers", null, Facts(run), Now);
            if (round < 3) Assert.Equal("implement", run.Current);
        }

        Assert.Equal("personal-validation", run.Current);
        Assert.Equal("blockers", run.PhaseOutcomes["phase-review"]);
    }

    [Fact]
    public void A_spent_review_budget_finds_the_gate_through_steps_already_passed()
    {
        // Ready sent the run back once, so build-test and the rest were passed already.
        var (run, configuration) = Walk(SequencerFixtures.DefaultLanes, "feature", until: "ready");
        LaneWalker.Complete(run, configuration, "ready", "missing", null, Facts(run), Now);

        for (var round = 1; round <= 2; round++)
        {
            LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
            LaneWalker.Complete(run, configuration, "review", "blockers", null, Facts(run), Now);
        }

        Assert.Equal("personal-validation", run.Current);
    }

    [Fact]
    public void Under_together_review_cannot_report_before_implement()
    {
        var (run, configuration) = Scoped(SequencerFixtures.EveryField, "feature");

        Assert.Equal("sequencer.wrong_step", Assert.Throws<SequencerRefusal>(() =>
            LaneWalker.Complete(run, configuration, "review", "clean", null, Facts(run), Now)).Code);
    }

    [Fact]
    public void A_next_slice_starts_reviews_budget_again()
    {
        var (run, configuration) = Scoped(SequencerFixtures.DefaultLanes, "feature");

        for (var slice = 1; slice <= 4; slice++)
        {
            LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
            LaneWalker.Complete(run, configuration, "review", "next-slice", null, Facts(run), Now);
            Assert.Equal("implement", run.Current);
        }
    }

    [Fact]
    public void Revise_scope_goes_back_to_scope_and_drops_the_lane()
    {
        var (run, configuration) = Scoped(SequencerFixtures.DefaultLanes, "feature");

        LaneWalker.Complete(run, configuration, "implement", "revise-scope", null, Facts(run), Now);

        Assert.Equal("scope", run.Current);
        Assert.Null(run.Lane);
        Assert.Null(run.Kind);
        Assert.Equal(["phase-update-base"], run.PhaseOutcomes.Keys);
    }

    [Fact]
    public void A_gate_takes_only_the_outcome_it_was_answered()
    {
        var (run, configuration) = Walk(SequencerFixtures.DefaultLanes, "feature", until: "personal-validation");

        Assert.Equal("sequencer.gate_not_answered", Assert.Throws<SequencerRefusal>(() =>
            LaneWalker.Complete(run, configuration, "personal-validation", "approve", null, Facts(run), Now)).Code);

        run.Decisions["personal-validation"] = new GateDecision("revise", null, null, null, "person", null, null, Now);

        Assert.Equal("sequencer.gate_not_answered", Assert.Throws<SequencerRefusal>(() =>
            LaneWalker.Complete(run, configuration, "personal-validation", "approve", null, Facts(run), Now)).Code);

        LaneWalker.Complete(run, configuration, "personal-validation", "revise", null, Facts(run), Now);
        Assert.Equal("implement", run.Current);
    }

    [Fact]
    public void An_approved_gate_moves_on_and_the_last_step_ends_the_run()
    {
        var (run, configuration) = Walk(SequencerFixtures.DefaultLanes, "feature", until: "personal-validation");
        run.Decisions["personal-validation"] = new GateDecision("approve", null, null, null, "person", null, null, Now);

        LaneWalker.Complete(run, configuration, "personal-validation", "approve", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "create-pr", "opened", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "report-back", "reported", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "summary", "summarized", null, Facts(run), Now);

        Assert.True(run.Done);
        Assert.True(LaneWalker.Describe(run, configuration)["done"]!.GetValue<bool>());
        Assert.Equal("sequencer.done", Assert.Throws<SequencerRefusal>(() =>
            LaneWalker.Complete(run, configuration, "summary", "summarized", null, Facts(run), Now)).Code);
    }

    [Fact]
    public void Off_the_default_branch_a_conditional_personal_validation_and_fact_gate_pass_and_an_inform_holds_nothing()
    {
        // The bug lane: a dependencies gate first, Personal Validation only into the default
        // branch, a pr-checks gate only into main or release/* under src/payments, then an inform.
        var run = SequencerFixtures.Run(SequencerFixtures.EveryField, target: "plan/factory");
        var configuration = LaneWalker.Parse(SequencerFixtures.EveryField);
        LaneWalker.Complete(run, configuration, "update-base", "updated", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "scope", "scoped", "defect", Facts(run), Now);

        Assert.Equal("dependencies", run.Current);
        run.Decisions["dependencies"] = new GateDecision("cleared", null, null, null, null, null, null, Now);
        LaneWalker.Complete(run, configuration, "dependencies", "cleared", null, Facts(run), Now);

        LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "review", "clean", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "build-test", "green", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "verify", "passed", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "spec-check", "aligned", null, Facts(run), Now);
        var atValidation = LaneWalker.Complete(run, configuration, "ready", "ready", null, Facts(run, "src/payments/Charge.cs"), Now);

        Assert.Equal("personal-validation", Assert.Single(atValidation).Step);
        Assert.Equal("create-pr", run.Current);

        var atChecks = LaneWalker.Complete(run, configuration, "create-pr", "opened", null, Facts(run, "src/payments/Charge.cs"), Now);

        var checks = Assert.Single(atChecks);
        Assert.Equal("pr-checks", checks.Step);
        Assert.Equal("target: main, release/*", checks.Condition);
        Assert.Equal(["pr-ready"], run.Informed);
        Assert.Equal("report-back", run.Current);
        Assert.Equal(["personal-validation", "pr-checks"], run.Skipped.Select(gate => gate.Step));
    }

    [Fact]
    public void A_fact_gate_whose_paths_the_change_misses_is_passed_over()
    {
        var run = SequencerFixtures.Run(SequencerFixtures.EveryField, target: "main");
        var configuration = LaneWalker.Parse(SequencerFixtures.EveryField);
        run.Lane = "bug";
        run.Kind = "defect";
        run.Current = "create-pr";

        var skipped = LaneWalker.Complete(run, configuration, "create-pr", "opened", null, Facts(run, "src/Other/Thing.cs"), Now);

        var checks = Assert.Single(skipped);
        Assert.Equal("paths: src/payments/**", checks.Condition);
        Assert.Equal("report-back", run.Current);
    }

    /// <summary>A run of the lane <paramref name="kind"/> picks, walked by clean outcomes to
    /// <paramref name="until"/>.</summary>
    private static (SequencerRun Run, JsonObject Configuration) Walk(string configuration, string kind, string until)
    {
        var (run, parsed) = Scoped(configuration, kind);
        var clean = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["plan"] = "planned", ["implement"] = "built", ["review"] = "clean", ["build-test"] = "green",
            ["verify"] = "passed", ["spec-check"] = "aligned", ["ready"] = "ready",
        };

        while (run.Current != until)
        {
            LaneWalker.Complete(run, parsed, run.Current, clean[run.Current], null, Facts(run), Now);
        }

        return (run, parsed);
    }
}
