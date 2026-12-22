using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// Who answers Personal Validation at Factory and Dark (local ADR 0081 §5): a switch sends the
/// change to the person; the run's own merge checks failing send it back; otherwise the reviewer
/// on another provider and the draft's checks decide, and the run waits while either is
/// missing.
/// </summary>
public sealed class StandInTests
{
    private static readonly Dictionary<string, string> Passed = new(StringComparer.Ordinal)
    {
        ["phase-review"] = "clean",
        ["phase-build-test"] = "green",
        ["phase-verify"] = "passed",
        ["phase-spec-check"] = "aligned",
        ["ready"] = "ready",
    };

    private static readonly StandInReview Approved = new(true, "openai", "gpt-6", "Looks right.", ChecksGreen: true);

    private static AutonomyRecord Record(AutonomySwitches? switches = null, params string[] protectedPaths) =>
        AutonomyRecord.Default("example") with
        {
            Level = AutonomyLevel.Factory,
            Switches = switches ?? new AutonomySwitches(),
            ProtectedPaths = protectedPaths,
        };

    [Fact]
    public void A_devbook_change_goes_to_the_person_while_its_switch_is_on()
    {
        var verdict = StandIn.Evaluate("flow-spec", Record(), [".devbook/arc42/x.md"], new Dictionary<string, string> { ["phase-check-review"] = "passed", ["ready"] = "ready" }, Approved);

        Assert.Equal(StandInOutcome.ToPerson, verdict.Outcome);
    }

    [Fact]
    public void A_devbook_change_is_the_stand_ins_once_its_switch_is_off()
    {
        var verdict = StandIn.Evaluate(
            "flow-spec",
            Record(new AutonomySwitches(DevbookChanges: false)),
            [".devbook/arc42/x.md"],
            new Dictionary<string, string> { ["phase-check-review"] = "passed", ["ready"] = "ready" },
            Approved);

        Assert.Equal(StandInOutcome.Approve, verdict.Outcome);
        Assert.Equal("openai", verdict.Provider);
        Assert.Equal("gpt-6", verdict.Model);
    }

    [Fact]
    public void A_code_change_touching_the_devbook_goes_to_the_person_while_its_switch_is_on()
    {
        Assert.Equal(StandInOutcome.ToPerson, StandIn.Evaluate("flow-code", Record(), ["src/App.cs", ".devbook/arc42/x.md"], Passed, Approved).Outcome);
        Assert.Equal(
            StandInOutcome.Approve,
            StandIn.Evaluate("flow-code", Record(new AutonomySwitches(DevbookChanges: false)), ["src/App.cs", ".devbook/arc42/x.md"], Passed, Approved).Outcome);
    }

    [Theory]
    [InlineData(".devbook/domain/work/requirements.md")]
    [InlineData(".devbook/domain/work/requirements.plans.md")]
    [InlineData(".devbook/domain/work/domain.invariants.md")]
    [InlineData(".devbook/domain/work/domain.plan.invariants.md")]
    public void A_code_change_touching_a_requirement_or_invariant_is_the_stand_ins(string path)
    {
        Assert.Equal(StandInOutcome.Approve, StandIn.Evaluate("flow-code", Record(), ["src/App.cs", path], Passed, Approved).Outcome);
    }

    [Theory]
    [InlineData(".devbook/arc42/adr/0080-a-decision.md")]
    [InlineData(".devbook/arc42/requirements.md")]
    [InlineData(".devbook/domain/work/context.md")]
    [InlineData(".devbook/domain/work/domain.md")]
    [InlineData(".devbook/domain/work/requirements/notes.md")]
    [InlineData(".devbook/Domain/work/requirements.md")]
    public void Any_other_devbook_path_goes_to_the_person_and_is_named(string path)
    {
        var verdict = StandIn.Evaluate("flow-code", Record(), [".devbook/domain/work/requirements.md", path], Passed, Approved);

        Assert.Equal(StandInOutcome.ToPerson, verdict.Outcome);
        Assert.Contains(path, verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_spec_lane_goes_to_the_person_even_when_it_touches_specs_alone()
    {
        var verdict = StandIn.Evaluate(
            "flow-spec",
            Record(),
            [".devbook/domain/work/requirements.md"],
            new Dictionary<string, string> { ["phase-check-review"] = "passed", ["ready"] = "ready" },
            Approved);

        Assert.Equal(StandInOutcome.ToPerson, verdict.Outcome);
        Assert.Contains("spec lane", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("infra/main.tf")]
    [InlineData("deploy/app.bicep")]
    [InlineData(".github/workflows/ci.yml")]
    [InlineData(".devbook/config.json")]
    [InlineData("src/Secrets/Vault.cs")]
    public void A_protected_path_goes_to_the_person(string path)
    {
        var verdict = StandIn.Evaluate("flow-code", Record(new AutonomySwitches(DevbookChanges: false), "src/Secrets/**"), ["src/App.cs", path], Passed, Approved);

        Assert.Equal(StandInOutcome.ToPerson, verdict.Outcome);
        Assert.Contains(path, verdict.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unreadable_change_set_goes_to_the_person_while_protected_areas_is_on()
    {
        Assert.Equal(StandInOutcome.ToPerson, StandIn.Evaluate("flow-code", Record(), null, Passed, Approved).Outcome);
        Assert.Equal(
            StandInOutcome.Approve,
            StandIn.Evaluate("flow-code", Record(new AutonomySwitches(ProtectedAreas: false)), null, Passed, Approved).Outcome);
    }

    [Theory]
    [InlineData("phase-review", "blockers")]
    [InlineData("phase-build-test", "red")]
    [InlineData("phase-verify", "failed")]
    [InlineData("phase-spec-check", "drift")]
    [InlineData("ready", "missing")]
    public void A_failing_merge_check_sends_the_change_back(string phase, string outcome)
    {
        var outcomes = new Dictionary<string, string>(Passed, StringComparer.Ordinal) { [phase] = outcome };

        var verdict = StandIn.Evaluate("flow-code", Record(), ["src/App.cs"], outcomes, Approved);

        Assert.Equal(StandInOutcome.Revise, verdict.Outcome);
    }

    [Fact]
    public void An_optional_block_the_lane_left_out_fails_nothing()
    {
        var outcomes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["phase-review"] = "clean", ["phase-build-test"] = "green", ["ready"] = "ready",
        };

        Assert.Equal(StandInOutcome.Approve, StandIn.Evaluate("flow-code", Record(), ["src/App.cs"], outcomes, Approved).Outcome);
    }

    [Fact]
    public void Without_a_reviewer_the_run_waits()
    {
        Assert.Equal(StandInOutcome.Wait, StandIn.Evaluate("flow-code", Record(), ["src/App.cs"], Passed, review: null).Outcome);
    }

    [Fact]
    public void The_reviewer_and_the_drafts_checks_decide()
    {
        Assert.Equal(StandInOutcome.Revise, StandIn.Evaluate("flow-code", Record(), ["src/App.cs"], Passed, Approved with { Approved = false }).Outcome);
        Assert.Equal(StandInOutcome.Revise, StandIn.Evaluate("flow-code", Record(), ["src/App.cs"], Passed, Approved with { ChecksGreen = false }).Outcome);
        Assert.Equal(StandInOutcome.Wait, StandIn.Evaluate("flow-code", Record(), ["src/App.cs"], Passed, Approved with { ChecksGreen = null }).Outcome);
        Assert.Equal(StandInOutcome.Approve, StandIn.Evaluate("flow-code", Record(), ["src/App.cs"], Passed, Approved).Outcome);
    }
}
