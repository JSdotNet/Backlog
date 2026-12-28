using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Checking;
using Backlog.Modules.Factory.UI;

namespace Backlog.Modules.Factory.UnitTests;

/// <summary>
/// The Factory map lined up by role (local ADR 0094 §23), over devbook's default lanes: each
/// lane's step for a role in that role's slot, Drafting with Implement and Check review with
/// Review, a skipped role an absent slot, an added gate or a second qualified phase in a slot of
/// its own right after the step it follows; an arrow across lanes landing on the nearest step;
/// each loop on its own track; and whether a step runs an agent or a skill.
/// </summary>
public sealed class FactoryMapSlotsTests
{
    private static FactoryMap Seed() => FactoryMap.TryParse(FactoryContractResources.DefaultLanes)!;

    private static FactoryMap Read(string configuration) => FactoryMap.TryParse(configuration)!;

    private static readonly string[] DefaultSlots =
        ["structure", "implement", "review", "build-test", "verify", "spec-check", "ready", "personal-validation", "create-pr", "report-back", "summary"];

    private static IEnumerable<string?> CellIds(FactoryMap map, string lane) =>
        map.Slots.Cells(lane).Select(step => step?.Id);

    [Theory]
    [InlineData("""{ "phase": "phase-implement", "skill": "my-plugin:my-skill" }""", FactoryRunnerKind.Skill, "my-plugin:my-skill")]
    [InlineData("""{ "phase": "phase-implement", "agent": "csharp-coding:coding" }""", FactoryRunnerKind.Agent, "csharp-coding:coding")]
    [InlineData("""{ "phase": "phase-implement" }""", FactoryRunnerKind.Agent, null)]
    public void A_step_says_whether_it_runs_an_agent_or_a_skill(string step, FactoryRunnerKind runner, string? named)
    {
        var implement = Read(OneLane(step)).Lane("solo")!.Step("implement")!;

        Assert.Equal((runner, named), (implement.Runner, implement.Agent));
    }

    [Fact]
    public void Changing_a_skill_step_s_runner_keeps_it_a_skill()
    {
        var configuration = Read(OneLane("""{ "phase": "phase-implement", "skill": "my-plugin:my-skill" }"""))
            .SetStepValue("solo", "implement", "agent", "my-plugin:other-skill");

        var implement = Read(configuration).Lane("solo")!.Step("implement")!;
        Assert.Equal((FactoryRunnerKind.Skill, "my-plugin:other-skill"), (implement.Runner, implement.Agent));
        Assert.DoesNotContain("\"agent\"", configuration, StringComparison.Ordinal);
    }

    [Fact]
    public void Changing_an_agent_step_s_runner_writes_its_agent()
    {
        var configuration = Seed().SetStepValue("bug", "implement", "agent", "csharp-coding:coding");

        var implement = Read(configuration).Lane("bug")!.Step("implement")!;
        Assert.Equal((FactoryRunnerKind.Agent, "csharp-coding:coding"), (implement.Runner, implement.Agent));
        Assert.DoesNotContain("\"skill\"", configuration, StringComparison.Ordinal);
    }

    [Fact]
    public void The_default_lanes_line_up_by_role()
    {
        var map = Seed();

        Assert.Equal(DefaultSlots, map.Slots.Slots.Select(slot => slot.Id));
        Assert.All(map.Slots.Slots, slot => Assert.True(slot.Canonical));
        Assert.Equal(
            ["plan", "implement", "review", "build-test", "verify", "spec-check", "ready", "personal-validation", "create-pr", "report-back", "summary"],
            CellIds(map, "feature"));
        Assert.Equal(
            [null, "implement", "review", "build-test", "verify", "spec-check", "ready", "personal-validation", "create-pr", "report-back", "summary"],
            CellIds(map, "bug"));
        Assert.Equal(
            [null, "drafting", "check-review", null, null, null, "ready", "personal-validation", "create-pr", "report-back", "summary"],
            CellIds(map, "spec"));
    }

    [Theory]
    [InlineData("bug", "structure", "Reproduce")]
    [InlineData("spec", "structure", "Structure")]
    [InlineData("spec", "build-test", "Build & test")]
    [InlineData("spec", "verify", "Verify")]
    [InlineData("spec", "spec-check", "Spec check")]
    public void A_role_a_lane_skips_is_an_absent_slot_named_for_the_role(string lane, string slotId, string name)
    {
        var slots = Seed().Slots;
        var slot = slots.Slots.ToList().FindIndex(s => s.Id == slotId);

        Assert.True(slots.Absent(lane, slot));
        Assert.Equal(name, slots.AbsentName(lane, slot));
    }

    [Theory]
    [InlineData("Reproduce", "defect")]
    [InlineData("Reproduce", "defect", "refactor")]
    [InlineData("Structure", "defect", "create")]
    [InlineData("Structure", "refactor")]
    public void The_first_role_a_lane_skips_is_named_for_the_kinds_the_lane_takes(string name, params string[] kinds)
    {
        var configuration = JsonNode.Parse(FactoryContractResources.DefaultLanes)!;
        configuration["lanes"]!["bug"]!["kinds"] = new JsonArray([.. kinds.Select(kind => JsonValue.Create(kind))]);
        var slots = Read(configuration.ToJsonString()).Slots;

        Assert.True(slots.Absent("bug", 0));
        Assert.Equal(name, slots.AbsentName("bug", 0));
    }

    [Fact]
    public void Structure_and_Reproduce_share_the_first_slot()
    {
        var map = Read(FactoryContracts.NextLanes);

        Assert.Equal(DefaultSlots, map.Slots.Slots.Select(slot => slot.Id));
        Assert.Equal((0, 0), (map.Slots.SlotOf("feature", "structure"), map.Slots.SlotOf("bug", "reproduce")));
    }

    [Fact]
    public void In_a_lane_with_both_Structure_and_Reproduce_the_second_gets_its_own_slot_after_the_first()
    {
        var configuration = JsonNode.Parse(FactoryContracts.NextLanes)!;
        var bug = configuration["lanes"]!["bug"]!;
        bug["steps"]!["structure"] = JsonNode.Parse("""{ "phase": "phase-structure", "next": { "structured": "reproduce", "revise-scope": "scope" } }""");
        bug["first"] = "structure";
        var map = Read(configuration.ToJsonString());

        Assert.Equal(["structure", "bug-reproduce", "implement"], map.Slots.Slots.Take(3).Select(slot => slot.Id));
        Assert.Equal(["structure", "reproduce", "implement"], CellIds(map, "bug").Take(3));
        Assert.Equal(["structure", null, "implement"], CellIds(map, "feature").Take(3));
    }

    [Fact]
    public void A_filled_slot_is_not_absent()
    {
        var slots = Seed().Slots;

        Assert.False(slots.Absent("spec", slots.SlotOf("spec", "drafting")));
    }

    [Fact]
    public void An_added_gate_gets_its_own_slot_right_after_the_step_it_follows()
    {
        var (configuration, gate) = Seed().InsertGate("feature", "review", FactoryGates.Approval);
        var slots = Read(configuration).Slots;

        Assert.Equal(
            ["structure", "implement", "review", "feature-approval", "build-test", "verify", "spec-check", "ready", "personal-validation", "create-pr", "report-back", "summary"],
            slots.Slots.Select(slot => slot.Id));
        var at = slots.SlotOf("feature", gate);
        Assert.Equal(3, at);
        Assert.Equal("feature", slots.Slots[at].OwnerLane);
        // Another lane has nothing there, and nothing it skipped either.
        Assert.Null(slots.Cells("bug")[at]);
        Assert.False(slots.Absent("bug", at));
    }

    [Fact]
    public void A_second_qualified_phase_gets_its_own_slot_and_a_first_takes_its_role()
    {
        const string configuration = """
            {
              "start": ["update-base", "scope"],
              "lanes": {
                "web": {
                  "name": "Web", "flow": "flow-code", "kinds": ["feature"], "first": "implement",
                  "steps": {
                    "implement": { "phase": "phase-implement", "next": "verify" },
                    "verify": { "phase": "phase-verify", "next": "verify-mobile" },
                    "verify-mobile": { "phase": "phase-verify:mobile", "next": "summary" },
                    "summary": { "phase": "phase-summary", "next": null }
                  }
                },
                "app": {
                  "name": "App", "flow": "flow-code", "kinds": ["defect"], "first": "implement",
                  "steps": {
                    "implement": { "phase": "phase-implement", "next": "verify-mobile" },
                    "verify-mobile": { "phase": "phase-verify:mobile", "next": "summary" },
                    "summary": { "phase": "phase-summary", "next": null }
                  }
                }
              }
            }
            """;
        var map = Read(configuration);

        Assert.Equal(["implement", "verify", "web-verify-mobile", "summary"], map.Slots.Slots.Select(slot => slot.Id));
        Assert.Equal(["implement", "verify", "verify-mobile", "summary"], CellIds(map, "web"));
        Assert.Equal(["implement", "verify-mobile", null, "summary"], CellIds(map, "app"));
    }

    [Theory]
    [InlineData("feature", "review", "spec", "check-review")]
    [InlineData("feature", "plan", "bug", "implement")]
    [InlineData("feature", "build-test", "spec", "check-review")]
    [InlineData("feature", "spec-check", "spec", "ready")]
    [InlineData("spec", "drafting", "feature", "implement")]
    [InlineData("bug", "ready", "spec", "ready")]
    public void An_arrow_across_lanes_lands_on_the_same_role_or_the_nearest_step(string fromLane, string fromStep, string toLane, string landsOn)
    {
        var slots = Seed().Slots;

        Assert.Equal(landsOn, slots.NearestStep(toLane, slots.SlotOf(fromLane, fromStep))?.Id);
    }

    [Fact]
    public void The_default_code_lanes_nest_the_ready_loop_outside_the_review_loop()
    {
        var map = Seed();

        foreach (var lane in new[] { "feature", "bug" })
        {
            Assert.Equal(
                [
                    new FactoryLoop(lane, "review", "implement", 2, 1, 3, Check: false, Depth: 0),
                    new FactoryLoop(lane, "ready", "implement", 6, 1, 2, Check: true, Depth: 1),
                ],
                map.Loops(lane));
        }
    }

    [Fact]
    public void The_default_spec_lane_has_one_loop_from_the_ready_check_back_to_Drafting()
    {
        Assert.Equal([new FactoryLoop("spec", "ready", "drafting", 6, 1, 2, Check: true, Depth: 0)], Seed().Loops("spec"));
    }

    [Fact]
    public void Each_overlapping_loop_gets_its_own_track()
    {
        var (configuration, gate) = Seed().InsertGate("feature", "build-test", FactoryGates.Approval);

        var loops = Read(configuration).Loops("feature");

        Assert.Equal(
            [("review", 0), (gate, 1), ("ready", 2)],
            loops.Select(loop => (loop.From, loop.Depth)));
    }

    [Fact]
    public void Loops_that_do_not_overlap_share_the_inner_track()
    {
        const string configuration = """
            {
              "start": ["update-base", "scope"],
              "lanes": {
                "solo": {
                  "name": "Solo", "flow": "flow-code", "kinds": ["feature"], "first": "implement",
                  "steps": {
                    "implement": { "phase": "phase-implement", "next": "review" },
                    "review": { "phase": "phase-review", "budget": 3, "next": { "clean": "build-test", "blockers": "implement" } },
                    "build-test": { "phase": "phase-build-test", "next": "verify" },
                    "verify": { "phase": "phase-verify", "budget": 2, "next": { "passed": "summary", "failed": "build-test" } },
                    "summary": { "phase": "phase-summary", "next": null }
                  }
                }
              }
            }
            """;

        Assert.Equal([("review", 0), ("verify", 0)], Read(configuration).Loops("solo").Select(loop => (loop.From, loop.Depth)));
    }

    private static string OneLane(string implement) => $$"""
        {
          "start": ["update-base", "scope"],
          "lanes": {
            "solo": {
              "name": "Solo", "flow": "flow-code", "kinds": ["feature"], "first": "implement",
              "steps": {
                "implement": {{implement}}
              }
            }
          }
        }
        """;
}
