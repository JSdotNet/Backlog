using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// The walk of devbook's engine contract (<b>The Sequencer</b>) over a pinned configuration: the
/// shared start, the lane Scope's kind picks, a step's <c>when</c>, the pairs a
/// <c>withPrevious</c> opens, the budget a hand-back spends and the first outcome a spent one
/// takes, the steps and gates passed over — recorded with why — and a gate's outcome held to the
/// answer it was given. <see cref="FactoryWalkVectorTests"/> holds the same walk to devbook's own
/// vectors; these cover what the vectors leave out.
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
    [InlineData("create", "feature", "structure")]
    [InlineData("defect", "bug", "reproduce")]
    [InlineData("arc42", "spec", "drafting")]
    [InlineData("architecture", "spec", "drafting")]
    public void Scope_picks_the_lane_that_claims_the_kind_and_skips_a_step_whose_when_does_not_hold(string kind, string lane, string first)
    {
        var (run, _) = Scoped(SequencerFixtures.DefaultLanes, kind);

        Assert.Equal(lane, run.Lane);
        Assert.Equal(kind, run.Kind);
        Assert.Equal(first, run.Current);
    }

    /// <remarks>Term: .devbook/domain/factory/domain.md#lane-walker</remarks>
    [Fact]
    public void Reproduce_without_a_budget_hands_back_to_Scope_more_than_once()
    {
        var (run, configuration) = Scoped(SequencerFixtures.DefaultLanes, "defect");
        Assert.Equal("reproduce", run.Current);

        LaneWalker.Complete(run, configuration, "reproduce", "revise-scope", null, Facts(run), Now);
        Assert.Equal("scope", run.Current);
        LaneWalker.Complete(run, configuration, "scope", "scoped", "defect", Facts(run), Now);
        LaneWalker.Complete(run, configuration, "reproduce", "revise-scope", null, Facts(run), Now);

        Assert.Equal("scope", run.Current);
        Assert.False(run.Done);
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

        // spec-approval's approve edge leads to structure, whose when skips it for a feature: both
        // are listed, the gate with its condition and the step with its when.
        Assert.Equal(["spec-approval", "structure"], run.Skipped.Select(passed => passed.Step));
        var skipped = run.Skipped[0];
        Assert.Equal("approval", skipped.Gate);
        Assert.Equal("""{"step":"spec-approval","gate":"approval","condition":{"target":"default-branch"}}""", skipped.ToAnswer().ToJsonString());
        Assert.Contains("plan/factory", skipped.Reason, StringComparison.Ordinal);
        Assert.Contains("main", skipped.Reason, StringComparison.Ordinal);
        Assert.Equal("""{"step":"structure","when":{"kinds":["create"]}}""", run.Skipped[1].ToAnswer().ToJsonString());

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
    public void Sliced_hands_implement_and_review_out_as_one_pair_until_an_edge_leaves_both()
    {
        var (run, configuration) = Scoped(SequencerFixtures.EveryField, "feature");

        var described = LaneWalker.Describe(run, configuration);
        var together = Assert.IsType<JsonArray>(described["together"]);
        Assert.Equal("sliced", described["mode"]!.GetValue<string>());
        Assert.Equal(["implement", "review"], together.Select(step => step!["step"]!.GetValue<string>()));
        Assert.Equal("csharp-coding:coding", together[0]!["fields"]!["agent"]!.GetValue<string>());
        Assert.Equal(3, together[1]!["budgetLeft"]!.GetValue<int>());

        LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
        Assert.Equal(new SequencerPair("implement", "review", "sliced"), run.At);

        LaneWalker.Complete(run, configuration, "review", "clean", null, Facts(run), Now);
        Assert.Null(run.At);
        Assert.Equal("build-test", run.Current);
    }

    [Fact]
    public void A_spent_review_budget_goes_on_by_reviews_first_outcome_not_round_again()
    {
        var (run, configuration) = Scoped(SequencerFixtures.DefaultLanes, "feature");

        for (var round = 1; round <= 3; round++)
        {
            LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
            LaneWalker.Complete(run, configuration, "review", "blockers", null, Facts(run), Now);
            Assert.Equal("implement", run.Current);
        }

        LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "review", "blockers", null, Facts(run), Now);

        // The fourth hand-back finds the budget spent: it goes on as clean would, the open
        // items carried in the runner's brief.
        Assert.Equal("build-test", run.Current);
        Assert.Equal("blockers", run.PhaseOutcomes["phase-review"]);
    }

    [Fact]
    public void A_clean_review_at_a_spent_budget_after_a_revise_goes_to_build_test_not_the_gate()
    {
        // v0.1.166 sent any outcome at a spent budget whose target the run had visited to the
        // next gate, skipping Build & Test, Verify, Spec Check and Ready.
        var (run, configuration) = Walk(SequencerFixtures.DefaultLanes, "feature", until: "personal-validation");
        run.Decisions["personal-validation"] = new GateDecision("revise", null, null, null, "person", null, null, Now);
        LaneWalker.Complete(run, configuration, "personal-validation", "revise", null, Facts(run), Now);

        for (var round = 1; round <= 3; round++)
        {
            LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
            LaneWalker.Complete(run, configuration, "review", "blockers", null, Facts(run), Now);
        }

        LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
        var review = LaneWalker.Describe(run, configuration);
        Assert.Equal("review", review["step"]!.GetValue<string>());
        Assert.Equal(0, review["budgetLeft"]!.GetValue<int>());

        LaneWalker.Complete(run, configuration, "review", "clean", null, Facts(run), Now);

        Assert.Equal("build-test", run.Current);
    }

    [Fact]
    public void The_ready_checks_missing_spends_its_budget_and_once_spent_goes_on_by_ready()
    {
        var (run, configuration) = Walk(SequencerFixtures.DefaultLanes, "feature", until: "ready");

        for (var round = 1; round <= 2; round++)
        {
            LaneWalker.Complete(run, configuration, "ready", "missing", null, Facts(run), Now);
            Assert.Equal("implement", run.Current);
            Assert.Equal(round, run.Spent["ready"]);
            (run, configuration) = WalkOn(run, configuration, until: "ready");
        }

        LaneWalker.Complete(run, configuration, "ready", "missing", null, Facts(run), Now);

        Assert.Equal("personal-validation", run.Current);
    }

    [Fact]
    public void Inside_a_pair_either_step_reports()
    {
        var (run, configuration) = Scoped(SequencerFixtures.EveryField, "feature");

        LaneWalker.Complete(run, configuration, "review", "clean", null, Facts(run), Now);

        Assert.Equal("build-test", run.Current);
    }

    [Fact]
    public void A_pair_whose_other_step_its_kind_skips_runs_alone()
    {
        // Verify together with Build & Test, Verify skipped for every kind but create: Build &
        // Test runs alone, and Verify's skip is listed.
        var parsed = LaneWalker.Parse(SequencerFixtures.DefaultLanes);
        var verify = parsed["lanes"]!["feature"]!["steps"]!["verify"]!.AsObject();
        verify["withPrevious"] = "together";
        verify["when"] = new JsonObject { ["kinds"] = new JsonArray("create") };
        verify["next"] = new JsonObject { ["passed"] = "spec-check", ["failed"] = "spec-check", ["skipped"] = "spec-check" };
        var (run, configuration) = Walk(parsed.ToJsonString(), "feature", until: "build-test");

        Assert.Null(run.At);
        Assert.Equal("phase-build-test", LaneWalker.Describe(run, configuration)["phase"]!.GetValue<string>());

        var skipped = LaneWalker.Complete(run, configuration, "build-test", "green", null, Facts(run), Now);

        Assert.Equal("verify", Assert.Single(skipped).Step);
        Assert.Equal("spec-check", run.Current);
    }

    [Fact]
    public void Scope_escalating_ends_the_run_with_the_reason()
    {
        var run = SequencerFixtures.Run(SequencerFixtures.DefaultLanes);
        var configuration = LaneWalker.Parse(SequencerFixtures.DefaultLanes);
        LaneWalker.Complete(run, configuration, "update-base", "updated", null, Facts(run), Now);

        LaneWalker.Complete(run, configuration, "scope", "escalate", null, Facts(run), Now);

        Assert.True(run.Done);
        Assert.Equal("""{"done":true,"reason":"escalate"}""", LaneWalker.Describe(run, configuration).ToJsonString());
    }

    [Fact]
    public void The_flow_and_the_kind_pick_the_lane()
    {
        var run = SequencerFixtures.Run(SequencerFixtures.DefaultLanes);
        run.Flow = "flow-spec";
        var configuration = LaneWalker.Parse(SequencerFixtures.DefaultLanes);
        LaneWalker.Complete(run, configuration, "update-base", "updated", null, Facts(run), Now);

        Assert.Equal("sequencer.kind_unclaimed", Assert.Throws<SequencerRefusal>(() =>
            LaneWalker.Complete(run, configuration, "scope", "scoped", "feature", Facts(run), Now)).Code);

        LaneWalker.Complete(run, configuration, "scope", "scoped", "arc42", Facts(run), Now);
        Assert.Equal("spec", run.Lane);
    }

    [Fact]
    public void A_lanes_pairs_are_each_paired_step_with_the_one_step_before_it()
    {
        var pairs = JsonNode.Parse(File.ReadAllText(Path.Combine(RepositoryRoot.Root.FullName, "tests", "Fixtures", "factory-conformance", "valid-pairs.json")))!["configuration"]!["lanes"]!;

        Assert.Equal(
            [new SequencerPair("implement", "review", "sliced"), new SequencerPair("build-test", "verify", "together")],
            LaneWalker.Pairs(pairs["feature"]!.AsObject()));
        Assert.Equal([new SequencerPair("drafting", "check-review", "together")], LaneWalker.Pairs(pairs["spec"]!.AsObject()));
        Assert.Empty(LaneWalker.Pairs(LaneWalker.Parse(SequencerFixtures.DefaultLanes)["lanes"]!["feature"]!.AsObject()));
    }

    [Fact]
    public void A_step_is_before_another_when_first_reaches_it_without_passing_the_other()
    {
        var feature = LaneWalker.Parse(SequencerFixtures.DefaultLanes)["lanes"]!["feature"]!.AsObject();

        Assert.True(LaneWalker.IsBefore(feature, "review", "implement"));
        Assert.True(LaneWalker.IsBefore(feature, "review", "scope"));
        Assert.False(LaneWalker.IsBefore(feature, "implement", "review"));
        // Ready's missing edge into Implement never makes Ready before it.
        Assert.False(LaneWalker.IsBefore(feature, "implement", "ready"));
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
        // The bug lane: Reproduce, a dependencies gate, Personal Validation only into the default
        // branch, a pr-checks gate only into main or release/* under src/payments, then an inform.
        var run = SequencerFixtures.Run(SequencerFixtures.EveryField, target: "plan/factory");
        var configuration = LaneWalker.Parse(SequencerFixtures.EveryField);
        LaneWalker.Complete(run, configuration, "update-base", "updated", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "scope", "scoped", "defect", Facts(run), Now);
        LaneWalker.Complete(run, configuration, "reproduce", "reproduced", null, Facts(run), Now);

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
        Assert.Equal("""{"target":"main, release/*","paths":["src/payments/**"]}""", checks.Condition!.ToJsonString());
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
        Assert.Equal("pr-checks", checks.Gate);
        Assert.Contains("none of these paths", checks.Reason, StringComparison.Ordinal);
        Assert.Equal("report-back", run.Current);
    }

    /// <summary>A run of the lane <paramref name="kind"/> picks, walked by clean outcomes to
    /// <paramref name="until"/>.</summary>
    private static (SequencerRun Run, JsonObject Configuration) Walk(string configuration, string kind, string until)
    {
        var (run, parsed) = Scoped(configuration, kind);
        return WalkOn(run, parsed, until);
    }

    /// <summary>The run walked on by clean outcomes from where it stands to
    /// <paramref name="until"/>.</summary>
    private static (SequencerRun Run, JsonObject Configuration) WalkOn(SequencerRun run, JsonObject parsed, string until)
    {
        var clean = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["structure"] = "structured", ["reproduce"] = "reproduced", ["implement"] = "built", ["review"] = "clean", ["build-test"] = "green",
            ["verify"] = "passed", ["spec-check"] = "aligned", ["ready"] = "ready",
        };

        while (run.Current != until)
        {
            LaneWalker.Complete(run, parsed, run.Current, clean[run.Current], null, Facts(run), Now);
        }

        return (run, parsed);
    }

    [Fact]
    public void Scope_continues_update_base_and_not_a_step_that_sent_the_run_back()
    {
        var run = SequencerFixtures.Run(SequencerFixtures.Continue);
        var configuration = LaneWalker.Parse(SequencerFixtures.Continue);

        LaneWalker.Complete(run, configuration, "update-base", "updated", null, Facts(run), Now);
        Assert.Equal("update-base", LaneWalker.Describe(run, configuration)["continues"]!.GetValue<string>());

        LaneWalker.Complete(run, configuration, "scope", "scoped", "feature", Facts(run), Now);
        LaneWalker.Complete(run, configuration, "implement", "revise-scope", null, Facts(run), Now);
        Assert.Equal("scope", run.Current);
        Assert.False(LaneWalker.Describe(run, configuration).ContainsKey("continues"));
    }

    [Theory]
    [InlineData("red", "build-test")]
    [InlineData("green", null)]
    public void A_step_reached_past_an_inform_takes_turns_and_keeps_its_chains_model(string outcome, string? continues)
    {
        // Build & Test leads to Verify itself on red, and past an inform on green.
        var edited = JsonNode.Parse(SequencerFixtures.Continue)!.AsObject();
        var steps = edited["lanes"]!["feature"]!["steps"]!.AsObject();
        steps["build-test"]!["next"] = new JsonObject { ["green"] = "tell", ["red"] = "verify" };
        steps["tell"] = JsonNode.Parse("""{ "gate": { "kind": "notification", "mode": "inform", "text": "Green." }, "next": "verify" }""");

        var (run, configuration) = Scoped(edited.ToJsonString(), "feature");
        LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "review", "clean", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "build-test", outcome, null, Facts(run), Now);

        var answer = LaneWalker.Describe(run, configuration);
        Assert.Equal("verify", answer["step"]!.GetValue<string>());
        Assert.Equal(continues, answer["continues"]?.GetValue<string>());
        Assert.Equal("sonnet", answer["fields"]!["model"]!.GetValue<string>());
    }

    [Fact]
    public void Blocked_leaves_the_session_a_step_continues()
    {
        var (run, configuration) = Scoped(SequencerFixtures.Continue, "feature");
        LaneWalker.Complete(run, configuration, "implement", "built", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "review", "clean", null, Facts(run), Now);
        LaneWalker.Complete(run, configuration, "build-test", "green", null, Facts(run), Now);

        LaneWalker.Complete(run, configuration, "verify", "blocked", null, Facts(run), Now);

        Assert.Equal("build-test", LaneWalker.Describe(run, configuration)["continues"]!.GetValue<string>());
    }
}
