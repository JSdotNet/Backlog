namespace Backlog.UI.Components.UnitTests;

/// <summary>The reader of a <c>run-stages</c> fence: every line is a stage, or the fence is none.</summary>
public sealed class RunStagesFenceTests
{
    [Fact]
    public void Each_line_is_a_stage_with_its_name_how_it_ended_and_what_it_reported()
    {
        var stages = RunStagesFence.Parse(
            "run-stages",
            "Scope · done: Two defects: one change · done: twice.\n\nVerify · skipped: No runtime change.\r\nBuild & Test · blocked: 2 tests fail.");

        Assert.Equal(
            [
                new RunStage("Scope", FlowStepTone.Done, "Done", "Two defects: one change · done: twice."),
                new RunStage("Verify", FlowStepTone.Skipped, "Skipped", "No runtime change."),
                new RunStage("Build & Test", FlowStepTone.Blocked, "Blocked", "2 tests fail.")
            ],
            stages);
    }

    [Theory]
    [InlineData("run-stages", "")]
    [InlineData("run-stages", "\n \n")]
    [InlineData("run-stages", "Scope · done: Fine.\nand a line that is no stage")]
    [InlineData("run-stages", "Scope · pending: Not yet.")]
    [InlineData("run-stages", "Scope · done:")]
    [InlineData("run-stages", " · done: Fine.")]
    [InlineData("text", "Scope · done: Fine.")]
    [InlineData(null, "Scope · done: Fine.")]
    public void A_fence_that_is_not_all_stages_reads_as_none(string? language, string text) =>
        Assert.Empty(RunStagesFence.Parse(language, text));

    [Theory]
    [InlineData("Review · blocked: Waiting.", true)]
    [InlineData("Scope · done: No evidence was reported.", true)]
    [InlineData("Scope · done: Fine.", false)]
    [InlineData("Verify · skipped: No runtime change.", false)]
    public void A_blocked_stage_and_one_without_evidence_need_attention(string line, bool expected) =>
        Assert.Equal(expected, Assert.Single(RunStagesFence.Parse("run-stages", line)).NeedsAttention);
}
