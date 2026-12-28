using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.UI;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The Factory map's reading of a configuration and its edits (local ADR 0094 §23), over
/// devbook's default lanes: each lane's steps in run order, the step a loop goes back to, and
/// every edit held to the factory contract's checker — a gate between two steps, a gate or an
/// optional block taken out, a kind moved between lanes, Review sliced with Implement — so an
/// edit the person makes on the map never trips a refusal the map could have avoided.
/// </summary>
public sealed class FactoryMapTests
{
    private static FactoryMap Seed() => FactoryMap.TryParse(FactoryContractResources.DefaultLanes)!;

    private static FactoryMap Read(string configuration) => FactoryMap.TryParse(configuration)!;

    private static void AssertValid(string configuration) =>
        Assert.Empty(FactoryChecker.Check(configuration));

    [Fact]
    public void The_default_lanes_read_in_run_order()
    {
        var map = Seed();

        Assert.Equal(["update-base", "scope"], map.Start);
        Assert.Equal(["feature", "bug", "spec"], map.Lanes.Select(lane => lane.Id));
        Assert.Equal(
            ["structure", "implement", "review", "build-test", "verify", "spec-check", "ready", "personal-validation", "create-pr", "report-back", "summary"],
            map.Lane("feature")!.Steps.Select(step => step.Id));
        Assert.Equal(
            ["drafting", "check-review", "ready", "personal-validation", "create-pr", "report-back", "summary"],
            map.Lane("spec")!.Steps.Select(step => step.Id));
    }

    [Fact]
    public void A_loop_names_the_step_it_goes_back_to_and_its_limit()
    {
        var feature = Seed().Lane("feature")!;

        var review = feature.Step("review")!;
        Assert.Equal("implement", review.BackTo);
        Assert.Equal(3, review.Budget);
        Assert.True(review.TakesBudget);

        Assert.Null(feature.Step("build-test")!.BackTo);
        Assert.Equal(FactoryStepKind.PersonalValidation, feature.Step("personal-validation")!.Kind);
        Assert.Null(feature.Step("personal-validation")!.BackTo);
    }

    [Fact]
    public void The_branch_labels_say_which_kinds_take_each_lane()
    {
        var map = Seed();

        Assert.Equal("other kinds", map.Lane("feature")!.RouteLabel);
        Assert.Equal("defect", map.Lane("bug")!.RouteLabel);
        Assert.Equal("flow-spec", map.Lane("spec")!.RouteLabel);
    }

    [Fact]
    public void Only_the_optional_blocks_and_added_gates_can_leave_a_lane()
    {
        var feature = Seed().Lane("feature")!;

        Assert.Equal(["structure", "verify", "spec-check"], feature.Steps.Where(step => step.Removable).Select(step => step.Id));
    }

    [Theory]
    [InlineData("approval")]
    [InlineData("notification-inform")]
    [InlineData("notification-ask")]
    [InlineData("dependencies")]
    [InlineData("no-impediment")]
    [InlineData("in-iteration")]
    public void A_gate_added_after_Review_sits_between_Review_and_Build_and_passes_the_checker(string gate)
    {
        var (configuration, id) = Seed().InsertGate("feature", "review", gate);

        AssertValid(configuration);
        var feature = Read(configuration).Lane("feature")!;
        var ids = feature.Steps.Select(step => step.Id).ToList();
        Assert.Equal(ids.IndexOf("review") + 1, ids.IndexOf(id));
        Assert.Equal(ids.IndexOf(id) + 1, ids.IndexOf("build-test"));
        Assert.Equal(gate, feature.Step(id)!.GateId);
    }

    [Theory]
    [InlineData("bug", "implement", "approval")]
    [InlineData("feature", "implement", "notification-ask")]
    [InlineData("spec", "drafting", "approval")]
    public void A_gate_whose_revise_goes_back_carries_a_limit_and_passes_the_checker(string lane, string after, string gate)
    {
        var (configuration, id) = Seed().InsertGate(lane, after, gate);

        AssertValid(configuration);
        var step = Read(configuration).Lane(lane)!.Step(id)!;
        Assert.Equal(FactoryMap.DefaultGateBudget, step.Budget);
    }

    [Fact]
    public void A_fact_gate_comes_with_its_longest_wait()
    {
        var (configuration, id) = Seed().InsertGate("bug", "implement", "dependencies");

        var step = Read(configuration).Lane("bug")!.Step(id)!;
        Assert.Equal("P3D", step.Timeout);
        Assert.True(step.TakesTimeout);
        Assert.Equal(FactoryGateTone.Fact, step.Tone);
    }

    [Fact]
    public void A_pull_request_checks_gate_after_Personal_Validation_passes_the_checker()
    {
        var (configuration, _) = Seed().InsertGate("feature", "personal-validation", FactoryGates.PrChecks);

        AssertValid(configuration);
    }

    [Fact]
    public void Two_gates_of_one_kind_get_their_own_ids()
    {
        var (first, a) = Seed().InsertGate("feature", "review", "approval");
        var (second, b) = Read(first).InsertGate("feature", "build-test", "approval");

        Assert.NotEqual(a, b);
        AssertValid(second);
    }

    [Fact]
    public void A_removed_gate_leaves_its_lane_as_it_was()
    {
        var seed = Seed();
        var (configuration, id) = seed.InsertGate("feature", "review", "approval");

        var removed = Read(configuration).RemoveStep("feature", id);

        AssertValid(removed);
        Assert.Equal(seed.Lane("feature")!.Steps.Select(s => s.Id), Read(removed).Lane("feature")!.Steps.Select(s => s.Id));
    }

    /// <summary>The step after the gate runs with Implement again, so the session it continues
    /// still names the model a later step in it names.</summary>
    [Theory]
    [InlineData("continue")]
    [InlineData("together")]
    [InlineData("sliced")]
    public void A_removed_gate_leaves_what_the_next_step_runs_with(string mode)
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        var steps = configuration["lanes"]!["bug"]!["steps"]!;
        steps["implement"]!["model"] = "opus";
        steps["review"]!["withPrevious"] = mode;
        if (mode == "continue")
        {
            steps["build-test"]!["withPrevious"] = mode;
            steps["build-test"]!["model"] = "opus";
        }

        AssertValid(configuration.ToJsonString());
        var (gated, id) = Read(configuration.ToJsonString()).InsertGate("bug", "implement", FactoryGates.Approval);

        var removed = Read(gated).RemoveStep("bug", id);

        AssertValid(removed);
        Assert.True(JsonNode.DeepEquals(configuration, JsonNode.Parse(removed)), removed);
    }

    [Fact]
    public void Leaving_Plan_out_starts_the_lane_on_Implement()
    {
        var removed = Read(FactoryContracts.EarlierLanes).RemoveStep("feature", "plan");

        AssertValid(removed);
        Assert.Equal("implement", Read(removed).Lane("feature")!.Steps[0].Id);
    }

    [Theory]
    [InlineData("phase-plan", "Structure")]
    [InlineData("phase-structure", "Structure")]
    [InlineData("phase-reproduce", "Reproduce")]
    [InlineData("phase-reproduce:api", "Reproduce (api)")]
    public void A_step_before_Implement_is_named_for_what_it_does(string phase, string name)
    {
        Assert.Equal(name, FactoryMap.PhaseName(phase));
    }

    [Theory]
    [InlineData("feature", "structure")]
    [InlineData("bug", "reproduce")]
    public void Leaving_a_new_block_out_starts_the_lane_on_Implement(string lane, string step)
    {
        var removed = Read(FactoryContractResources.DefaultLanes).RemoveStep(lane, step);

        AssertValid(removed);
        Assert.Equal("implement", Read(removed).Lane(lane)!.Steps[0].Id);
    }

    [Theory]
    [MemberData(nameof(FactoryContracts.OneSetOfNames), MemberType = typeof(FactoryContracts))]
    public void An_edit_keeps_every_block_name_as_the_file_writes_it(string configuration)
    {
        var edited = Read(configuration).SetBudget("bug", "review", 5);

        AssertValid(edited);
        Assert.Equal(Phases(configuration), Phases(edited));

        static IEnumerable<string?> Phases(string text) => Read(text).Lanes.SelectMany(lane => lane.Steps).Select(step => step.Phase);
    }

    [Fact]
    public void A_required_block_cannot_be_removed()
    {
        Assert.Throws<InvalidOperationException>(() => Seed().RemoveStep("feature", "review"));
    }

    [Fact]
    public void Review_sliced_with_Implement_is_drawn_as_one_pair()
    {
        var configuration = Seed().SetWithPrevious("feature", "review", FactoryMap.Sliced);

        AssertValid(configuration);
        var feature = Read(configuration).Lane("feature")!;
        var at = feature.Steps.ToList().FindIndex(step => step.Id == "implement");
        Assert.Equal(FactoryMap.Sliced, feature.Step("review")!.WithPrevious);
        Assert.True(feature.PairsAt(at));
        Assert.False(Seed().Lane("feature")!.PairsAt(at));
    }

    [Fact]
    public void Taking_turns_again_leaves_with_previous_out()
    {
        var paired = Read(Seed().SetWithPrevious("feature", "review", FactoryMap.Sliced));
        var configuration = paired.SetWithPrevious("feature", "review", FactoryMap.InTurns);

        AssertValid(configuration);
        Assert.Null(JsonNode.Parse(configuration)!["lanes"]!["feature"]!["steps"]!["review"]!["withPrevious"]);
    }

    [Fact]
    public void Verify_set_in_build_and_tests_session_is_saved_and_is_no_pair()
    {
        var configuration = Seed().SetWithPrevious("feature", "verify", FactoryMap.Continue);

        AssertValid(configuration);
        var feature = Read(configuration).Lane("feature")!;
        Assert.Equal(FactoryMap.Continue, feature.Step("verify")!.WithPrevious);
        Assert.False(feature.PairsAt(feature.Steps.ToList().FindIndex(step => step.Id == "build-test")));
    }

    [Fact]
    public void A_scope_that_continues_reads_as_scope_and_survives_an_edit()
    {
        var continued = JsonNode.Parse(FactoryContractResources.DefaultLanes)!.AsObject();
        continued["start"] = JsonNode.Parse("""["update-base", { "step": "scope", "withPrevious": "continue" }]""");

        var map = Read(continued.ToJsonString());
        Assert.Equal(["update-base", "scope"], map.Start);
        Assert.True(map.ScopeContinues);
        Assert.False(Seed().ScopeContinues);

        var edited = map.SetStepValue("bug", "implement", "model", "opus");
        AssertValid(edited);
        Assert.True(JsonNode.DeepEquals(continued["start"], JsonNode.Parse(edited)!["start"]));
    }

    [Fact]
    public void A_pair_the_checker_refuses_stays_a_draft_with_its_refusal()
    {
        // Sliced reads slices, and only Implement builds them: Verify after Build & Test cannot.
        var configuration = Seed().SetWithPrevious("feature", "verify", FactoryMap.Sliced);

        Assert.Contains(FactoryChecker.Check(configuration), refusal => refusal.Code == "sliced-without-slices");
    }

    [Fact]
    public void A_step_takes_an_agent_a_model_and_an_effort_and_an_empty_one_goes_back_to_the_default()
    {
        var map = Seed();
        var configuration = map.SetStepValue("bug", "implement", "agent", "csharp-coding:coding");
        configuration = Read(configuration).SetStepValue("bug", "implement", "model", "opus");
        configuration = Read(configuration).SetStepValue("bug", "implement", "effort", "high");

        AssertValid(configuration);
        var implement = Read(configuration).Lane("bug")!.Step("implement")!;
        Assert.Equal(("csharp-coding:coding", "opus", "high"), (implement.Agent, implement.Model, implement.Effort));

        var cleared = Read(configuration).SetStepValue("bug", "implement", "model", " ");
        Assert.Null(Read(cleared).Lane("bug")!.Step("implement")!.Model);
    }

    [Fact]
    public void With_nothing_configured_the_suggestions_are_the_known_agents_and_models()
    {
        var map = Seed();

        Assert.Equal(FactoryMap.Agents, map.AgentSuggestions);
        Assert.Equal(["opus", "sonnet", "haiku", "fable", "inherit"], map.ModelSuggestions);
    }

    [Fact]
    public void The_suggestions_add_what_the_configuration_already_names_once_each_after_the_known_ones()
    {
        var configuration = Seed().SetStepValue("bug", "implement", "agent", "my-plugin:my-agent");
        configuration = Read(configuration).SetStepValue("feature", "implement", "agent", "csharp-coding:coding");
        configuration = Read(configuration).SetStepValue("feature", "review", "agent", "my-plugin:my-agent");
        configuration = Read(configuration).SetStepValue("bug", "implement", "model", "claude-opus-5-5");
        configuration = Read(configuration).SetStepValue("feature", "implement", "model", "Opus");

        var map = Read(configuration);

        Assert.Equal([.. FactoryMap.Agents, "my-plugin:my-agent"], map.AgentSuggestions);
        Assert.Equal(["opus", "sonnet", "haiku", "fable", "inherit", "claude-opus-5-5"], map.ModelSuggestions);
    }

    [Fact]
    public void A_loop_without_a_limit_is_the_checker_s_unbounded_cycle()
    {
        var configuration = Seed().SetBudget("bug", "review", null);

        Assert.Contains(FactoryChecker.Check(configuration), refusal => refusal.Code == FactoryRefusalCodes.UnboundedCycle);
    }

    [Fact]
    public void A_gate_limited_to_the_default_branch_and_to_paths_passes_the_checker()
    {
        var (added, id) = Seed().InsertGate("feature", "review", "approval");
        var configuration = Read(added).SetAppliesWhen("feature", id, FactoryMap.DefaultBranch, ["src/payments/**"]);

        AssertValid(configuration);
        var gate = Read(configuration).Lane("feature")!.Step(id)!;
        Assert.Equal(FactoryMap.DefaultBranch, gate.AppliesTarget);
        Assert.Equal(["src/payments/**"], gate.AppliesPaths);

        var always = Read(configuration).SetAppliesWhen("feature", id, null, null);
        Assert.Null(Read(always).Lane("feature")!.Step(id)!.AppliesTarget);
    }

    [Fact]
    public void Personal_Validation_limited_to_the_default_branch_passes_the_checker()
    {
        var configuration = Seed().SetAppliesWhen("bug", "personal-validation", FactoryMap.DefaultBranch, ["ignored/**"]);

        AssertValid(configuration);
        Assert.Equal(FactoryMap.DefaultBranch, Read(configuration).Lane("bug")!.Step("personal-validation")!.AppliesTarget);
    }

    [Fact]
    public void Editing_Personal_Validations_condition_keeps_its_small_change_limits()
    {
        var root = JsonNode.Parse(Seed().SetAppliesWhen("bug", "personal-validation", FactoryMap.DefaultBranch, null))!;
        root["lanes"]!["bug"]!["steps"]!["personal-validation"]!["appliesWhen"]!["unlessSmall"] =
            JsonNode.Parse("""{ "files": 3, "lines": 40, "paths": ["docs/**"] }""");

        var edited = Read(root.ToJsonString()).SetAppliesWhen("bug", "personal-validation", FactoryMap.DefaultBranch, null);
        AssertValid(edited);
        Assert.Contains("unlessSmall", edited, StringComparison.Ordinal);

        Assert.DoesNotContain("unlessSmall", Read(edited).SetAppliesWhen("bug", "personal-validation", null, null), StringComparison.Ordinal);
    }

    [Fact]
    public void A_kind_moved_to_another_lane_leaves_the_lane_that_held_it()
    {
        var configuration = Seed().MoveKind("refactor", "bug");

        AssertValid(configuration);
        var map = Read(configuration);
        Assert.DoesNotContain("refactor", map.Lane("feature")!.Kinds);
        Assert.Contains("refactor", map.Lane("bug")!.Kinds);
    }

    [Theory]
    [InlineData("arc42")]
    [InlineData("architecture")]
    public void The_architecture_kind_moves_whichever_name_the_lane_claims_it_by(string kind)
    {
        const string id = "second";
        var root = JsonNode.Parse(Seed().ToJson())!;
        root["lanes"]![id] = root["lanes"]!["spec"]!.DeepClone();
        root["lanes"]![id]!["kinds"] = new JsonArray();

        var configuration = Read(root.ToJsonString()).MoveKind(kind, id);

        AssertValid(configuration);
        var map = Read(configuration);

        Assert.False(map.Lane("spec")!.Takes("arc42"));
        Assert.False(map.Lane("spec")!.Takes("architecture"));
        Assert.True(map.Lane(id)!.Takes("arc42"));
        Assert.True(map.Lane(id)!.Takes("architecture"));
        Assert.Single(map.KindsFor("flow-spec"), offered => offered is "arc42" or "architecture");
    }

    [Fact]
    public void A_new_lane_copies_the_Bug_lane_and_says_it_takes_no_kind_yet()
    {
        var (configuration, id) = Read(FactoryContracts.EarlierLanes).AddLane();

        var map = Read(configuration);
        var lane = map.Lane(id)!;
        Assert.Equal("New lane", lane.Name);
        Assert.Empty(lane.Kinds);
        Assert.Equal(map.Lane("bug")!.Steps.Select(s => s.Id), lane.Steps.Select(s => s.Id));
        Assert.Equal(["New lane takes no kind yet. Open the lane and tick one."], map.Gaps());

        var taken = map.MoveKind("refactor", id);
        AssertValid(Read(taken).RenameLane(id, "Hotfix"));
    }

    [Fact]
    public void A_new_lane_leaves_Reproduce_out_of_the_copy()
    {
        var (configuration, id) = Read(FactoryContractResources.DefaultLanes).AddLane();

        var map = Read(configuration);
        Assert.Equal("reproduce", map.Lane("bug")!.Steps[0].Id);
        Assert.Equal(map.Lane("bug")!.Steps.Skip(1).Select(step => step.Id), map.Lane(id)!.Steps.Select(step => step.Id));
        AssertValid(map.MoveKind("refactor", id));
    }

    /// <summary>The first step has none before it to run with, and the map offers no control to
    /// clear a pairing there.</summary>
    [Theory]
    [InlineData("continue")]
    [InlineData("together")]
    public void A_new_lane_that_starts_after_Reproduce_drops_what_its_first_step_ran_with(string mode)
    {
        var paired = Read(FactoryContractResources.DefaultLanes).SetWithPrevious("bug", "implement", mode);
        AssertValid(paired);

        var (configuration, id) = Read(paired).AddLane();

        AssertValid(Read(configuration).MoveKind("refactor", id));
        Assert.Equal(mode, Read(configuration).Lane("bug")!.Step("implement")!.WithPrevious);
    }

    [Theory]
    [InlineData(false, "bug", "reproduce", "continue")]
    [InlineData(false, "bug", "reproduce", "together")]
    [InlineData(true, "feature", "plan", "continue")]
    public void Leaving_the_first_step_out_drops_what_the_next_one_ran_with(bool earlier, string lane, string first, string mode)
    {
        var paired = Read(FactoryContracts.Lanes(earlier)).SetWithPrevious(lane, "implement", mode);
        AssertValid(paired);

        var removed = Read(paired).RemoveStep(lane, first);

        AssertValid(removed);
        Assert.Null(Read(removed).Lane(lane)!.Steps[0].WithPrevious);
    }

    /// <summary>The default lanes with an approval first in the Bug lane, before Reproduce,
    /// and Implement run with Reproduce by <paramref name="mode"/>.</summary>
    private static FactoryMap GateBeforeReproduce(string mode)
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        var bug = configuration["lanes"]!["bug"]!;
        bug["steps"]!["hold"] = JsonNode.Parse("""{ "gate": { "kind": "approval" }, "next": { "approve": "reproduce", "revise": "scope", "decline": "summary" } }""");
        bug["steps"]!["implement"]!["withPrevious"] = mode;
        bug["first"] = "hold";
        AssertValid(configuration.ToJsonString());
        return Read(configuration.ToJsonString());
    }

    [Theory]
    [InlineData("continue")]
    [InlineData("together")]
    public void A_new_lane_with_a_gate_before_Reproduce_drops_what_Implement_ran_with(string mode)
    {
        var (configuration, id) = GateBeforeReproduce(mode).AddLane();

        AssertValid(Read(configuration).MoveKind("refactor", id));
        Assert.Null(Read(configuration).Lane(id)!.Step("implement")!.WithPrevious);
    }

    [Theory]
    [InlineData("continue")]
    [InlineData("together")]
    public void Leaving_Reproduce_out_after_a_gate_drops_what_Implement_ran_with(string mode)
    {
        var removed = GateBeforeReproduce(mode).RemoveStep("bug", "reproduce");

        AssertValid(removed);
        Assert.Null(Read(removed).Lane("bug")!.Step("implement")!.WithPrevious);
    }

    [Fact]
    public void Leaving_Verify_out_after_a_gate_drops_what_Spec_check_ran_with()
    {
        var (gated, _) = Read(FactoryContractResources.DefaultLanes).InsertGate("bug", "build-test", FactoryGates.Approval);
        var paired = Read(gated).SetWithPrevious("bug", "spec-check", "continue");
        AssertValid(paired);

        var removed = Read(paired).RemoveStep("bug", "verify");

        AssertValid(removed);
        Assert.Null(Read(removed).Lane("bug")!.Step("spec-check")!.WithPrevious);
    }

    [Fact]
    public void Leaving_a_later_step_out_makes_the_next_one_take_turns()
    {
        var paired = Read(FactoryContractResources.DefaultLanes).SetWithPrevious("bug", "spec-check", "continue");

        var removed = Read(paired).RemoveStep("bug", "verify");

        AssertValid(removed);
        Assert.Null(Read(removed).Lane("bug")!.Step("spec-check")!.WithPrevious);
    }

    [Theory]
    [InlineData("continue")]
    [InlineData("together")]
    public void Leaving_Verify_out_between_a_pair_and_Spec_check_passes_the_checker(string mode)
    {
        var overlapping = Read(FactoryContractResources.DefaultLanes).SetWithPrevious("bug", "build-test", "together");
        var paired = Read(overlapping).SetWithPrevious("bug", "spec-check", mode);
        AssertValid(paired);

        AssertValid(Read(paired).RemoveStep("bug", "verify"));
    }

    /// <summary>The default lanes with Reproduce on <c>opus</c>, Implement in its session, and
    /// Review in that session too, naming the model.</summary>
    private static FactoryMap OneSessionFromReproduce()
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        var steps = configuration["lanes"]!["bug"]!["steps"]!;
        steps["reproduce"]!["model"] = "opus";
        steps["implement"]!["withPrevious"] = "continue";
        steps["review"]!["withPrevious"] = "continue";
        steps["review"]!["model"] = "opus";
        AssertValid(configuration.ToJsonString());
        return Read(configuration.ToJsonString());
    }

    [Fact]
    public void Leaving_Reproduce_out_keeps_the_model_the_session_ran_on()
    {
        var removed = OneSessionFromReproduce().RemoveStep("bug", "reproduce");

        AssertValid(removed);
        Assert.Equal("opus", Read(removed).Lane("bug")!.Step("implement")!.Model);
    }

    [Fact]
    public void A_new_lane_keeps_the_model_the_session_ran_on()
    {
        var (configuration, id) = OneSessionFromReproduce().AddLane();

        AssertValid(Read(configuration).MoveKind("refactor", id));
        Assert.Equal("opus", Read(configuration).Lane(id)!.Step("implement")!.Model);
    }

    /// <summary>Every arrangement the checker accepts is reached by setting one step at a time,
    /// since setting a mode on another step never lifts a refusal. The steps after the ready check
    /// are left as they are: none can be taken out, and the check comes between them and the rest.</summary>
    [Fact]
    public void Leaving_any_step_out_of_any_accepted_arrangement_passes_the_checker()
    {
        string[] modes = [FactoryMap.InTurns, FactoryMap.Together, FactoryMap.Sliced, FactoryMap.Continue];
        var bug = Read(FactoryContractResources.DefaultLanes).Lane("bug")!;
        var accepted = bug.Steps
            .TakeWhile(step => step.Kind == FactoryStepKind.Phase)
            .Aggregate(
                new List<string> { FactoryContractResources.DefaultLanes },
                (held, step) => [.. held
                    .SelectMany(configuration => modes.Select(mode => Read(configuration).SetWithPrevious("bug", step.Id, mode)))
                    .Where(configuration => FactoryChecker.Check(configuration).Count == 0)]);

        var refused = accepted
            .SelectMany(configuration => bug.Steps.Where(step => step.Removable).Select(step => (step.Id, Before: configuration, After: Read(configuration).RemoveStep("bug", step.Id))))
            .Select(edit => (edit.Id, Modes: Modes(edit.Before), Refusals: string.Join("; ", FactoryChecker.Check(edit.After))))
            .Where(edit => edit.Refusals.Length > 0)
            .Select(edit => $"{edit.Id} out of [{edit.Modes}]: {edit.Refusals}")
            .ToList();

        Assert.True(accepted.Count > 50, $"Only {accepted.Count} arrangements were accepted.");
        Assert.Empty(refused);

        static string Modes(string configuration) => string.Join(", ", Read(configuration).Lane("bug")!.Steps
            .Where(step => step.WithPrevious is not null)
            .Select(step => $"{step.Id} {step.WithPrevious}"));
    }

    [Theory]
    [InlineData("3 days", "P3D")]
    [InlineData("2 hours", "PT2H")]
    [InlineData("45 min", "PT45M")]
    [InlineData("1 week", "P1W")]
    [InlineData("p2d", "P2D")]
    [InlineData("soon", null)]
    [InlineData("P", null)]
    [InlineData("PT", null)]
    [InlineData("99999999999 days", null)]
    [InlineData("", null)]
    public void A_wait_reads_as_words_or_as_a_duration(string typed, string? expected)
    {
        Assert.Equal(expected, FactoryMap.ParseDuration(typed));
    }

    [Theory]
    [InlineData("P3D", "3 days")]
    [InlineData("PT2H", "2 hours")]
    [InlineData("P1D", "1 day")]
    public void A_wait_is_described_in_words(string iso, string words)
    {
        Assert.Equal(words, FactoryMap.DescribeDuration(iso));
    }

    [Fact]
    public void Text_that_is_no_configuration_is_not_drawn()
    {
        Assert.Null(FactoryMap.TryParse("not json"));
        Assert.Null(FactoryMap.TryParse("{}"));
    }

    [Fact]
    public void A_refusal_is_said_where_it_applies()
    {
        var map = Seed();

        Assert.Equal(
            "Bug lane, Review goes back without a limit.",
            FactoryProblems.Describe(map, new FactoryRefusal(FactoryRefusalCodes.UnboundedCycle, "lanes.bug.steps.review")));
        Assert.Equal(
            "The kind defect has no lane.",
            FactoryProblems.Describe(map, new FactoryRefusal(FactoryRefusalCodes.KindUnclaimed, "flow-code/defect")));
    }

    [Fact]
    public void A_file_that_mixes_the_block_names_says_so_and_what_to_use()
    {
        var map = Read(FactoryContractResources.DefaultLanes.Replace(
            "\"phase\": \"phase-structure\"", "\"phase\": \"phase-plan\"", StringComparison.Ordinal));

        Assert.Equal("Structure", map.Lane("feature")!.Step("structure")!.Name);
        Assert.Equal(
            "Feature lane, Structure names phase-plan in a configuration that also uses the new block names. Old and new names cannot be mixed: use phase-structure, which reports structured instead of planned.",
            FactoryProblems.Describe(map, new FactoryRefusal(FactoryRefusalCodes.UnknownBlock, "lanes.feature.steps.structure")));
    }

    [Fact]
    public void A_block_delivery_does_not_have_is_said_as_one_in_a_file_with_the_new_names()
    {
        var map = Read(FactoryContractResources.DefaultLanes.Replace(
            "\"phase\": \"phase-verify\"", "\"phase\": \"phase-polish\"", StringComparison.Ordinal));

        Assert.Equal(
            "Feature lane, phase-polish names a block delivery does not have.",
            FactoryProblems.Describe(map, new FactoryRefusal(FactoryRefusalCodes.UnknownBlock, "lanes.feature.steps.verify")));
    }

    [Fact]
    public void A_bare_shape_refusal_gives_way_to_what_the_map_can_name()
    {
        var (configuration, _) = Seed().AddLane();
        var map = Read(configuration);

        var problems = FactoryProblems.Describe(map, FactoryChecker.Check(configuration));

        Assert.Equal(["New lane takes no kind yet. Open the lane and tick one."], problems);
    }
}
