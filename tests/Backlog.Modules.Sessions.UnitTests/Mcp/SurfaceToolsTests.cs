using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Modules.Sessions.Contracts;

using ModelContextProtocol;

namespace Backlog.Modules.Sessions.UnitTests.Mcp;

/// <summary>
/// The delivery surface's eight tools over the port that implements them.
/// <para>
/// These are about the layer and nothing under it. Whether a stage index out of
/// range is refused, whether a run file is written atomically, whether
/// <c>start_run</c> reattaches — all of that belongs to
/// <c>LocalDeliverySurfaceLifecycle</c> and is held by
/// <c>DeliverySurfaceLifecycleTests</c> against the real adapter and real files.
/// What is only true here is that each tool reaches the operation it names,
/// hands over the arguments it was given without interpreting them, and projects
/// the answer instead of passing a module's DTO out onto the wire.
/// </para>
/// </summary>
public class SurfaceToolsTests
{
    private const string Worktree = @"D:\Repos\Backlog\.claude\worktrees\example";

    [Fact]
    public async Task Open_dashboard_answers_with_what_the_application_did()
    {
        var surface = new FakeDeliverySurfaceLifecycle(DeliverySurfaceActivation.Unattached);

        var opened = await new SurfaceToolsUnderTest(surface).OpenDashboard.OpenDashboardAsync(cancellationToken: TestContext.Current.CancellationToken);

        // The member name, not the ordinal. The enum's own doc calls its order
        // load-bearing, so a number here would re-point the day a member is
        // inserted — and a caller reading "1" has no way to notice.
        Assert.Equal("Unattached", opened.Activation);
        Assert.Equal("The Sessions pane is showing.", opened.Answer);
        Assert.Equal([DeliverySurfaceOperations.OpenDashboard], surface.Calls);
    }

    /// <summary>
    /// The one field of <c>start_run</c>'s answer a caller must not drop: a
    /// reattached run continues from the first stage that is not done, and a
    /// caller that ignored this would restart a flow and redo work the run has
    /// already recorded.
    /// </summary>
    [Fact]
    public async Task Start_run_carries_the_stage_list_over_and_reports_a_reattach()
    {
        var surface = new FakeDeliverySurfaceLifecycle();

        var started = await new SurfaceToolsUnderTest(surface).StartRun.StartRunAsync(
            Worktree,
            "flow-code",
            "Expose the delivery surface",
            ["Update Base", "Scope Discovery", "Implementation"],
            changeKind: "new-functionality",
            sessionId: "session-1",
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("run-1", started.RunId);
        Assert.True(started.Resumed);

        Assert.Equal(Worktree, surface.Worktree);
        Assert.Equal(["Update Base", "Scope Discovery", "Implementation"], surface.Stages);
        Assert.Equal("new-functionality", surface.ChangeKind);
        Assert.Equal("session-1", surface.SessionId);

        // Nothing said about what started it: the port is told nothing, which it
        // reads as attended.
        Assert.Null(surface.Trigger);
        Assert.Null(surface.Schedule);
        Assert.Null(surface.Repository);
    }

    /// <summary>
    /// The three fields the delivery engine added for a scheduled run reach the port
    /// under the names the contract spells them — <c>trigger</c>, <c>schedule</c>,
    /// <c>repo</c> — and a sweep's verdicts reach it on <c>finish_run</c> row for row.
    /// </summary>
    [Fact]
    public async Task A_scheduled_run_says_what_fired_it_and_closes_with_its_verdicts()
    {
        var surface = new FakeDeliverySurfaceLifecycle();
        var tools = new SurfaceToolsUnderTest(surface);

        await tools.StartRun.StartRunAsync(
            Worktree,
            "schedule-devbook-sweep",
            "devbook-pull-sweep",
            ["Verify", "Resolve", "Report"],
            trigger: "scheduled",
            schedule: "devbook-pull-sweep",
            repo: "JSdotNet/Backlog",
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("scheduled", surface.Trigger);
        Assert.Equal("devbook-pull-sweep", surface.Schedule);
        Assert.Equal("JSdotNet/Backlog", surface.Repository);

        await tools.FinishRun.FinishRunAsync(
            Worktree,
            "run-1",
            "done",
            "One group captured.",
            verdicts:
            [
                new SyncUnitVerdictInput(
                    ".devbook/domain/sessions/domain.md#delivery-run",
                    "aggregate",
                    "pull",
                    ".devbook/domain/sessions/context.md",
                    "code-ahead",
                    "pr",
                    "https://github.com/JSdotNet/Backlog/pull/950",
                    [new SyncChapterVerdictInput(".devbook/domain/sessions/domain.md#delivery-run", "code-ahead", "Trigger is stored; the chapter does not say so.")])
            ],
            cancellationToken: TestContext.Current.CancellationToken);

        var unit = Assert.Single(surface.Verdicts!);
        Assert.Equal(".devbook/domain/sessions/domain.md#delivery-run", unit.Unit);
        Assert.Equal("code-ahead", unit.Verdict);
        Assert.Equal("https://github.com/JSdotNet/Backlog/pull/950", unit.Link);

        var chapter = Assert.Single(unit.Chapters);
        Assert.Equal("Trigger is stored; the chapter does not say so.", chapter.Evidence);
    }

    [Fact]
    public async Task A_run_finished_without_verdicts_hands_the_port_none()
    {
        var surface = new FakeDeliverySurfaceLifecycle();

        await new SurfaceToolsUnderTest(surface).FinishRun.FinishRunAsync(Worktree, "run-1", "done", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(surface.Verdicts);
        Assert.Null(surface.Quality);
    }

    [Fact]
    public async Task A_run_finished_with_its_quality_facts_hands_the_port_the_object()
    {
        var surface = new FakeDeliverySurfaceLifecycle();

        await new SurfaceToolsUnderTest(surface).FinishRun.FinishRunAsync(
            Worktree,
            "run-1",
            "done",
            quality: Element("""{"reviewRounds":{"reportedBy":"Review","total":3},"escapedDefects":{"total":1,"items":[{"foundAt":"Verify","summary":"x"}]}}"""),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(3, surface.Quality!["reviewRounds"]!["total"]!.GetValue<int>());
        Assert.Equal("Verify", surface.Quality["escapedDefects"]!["items"]![0]!["foundAt"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("\"three rounds\"")]
    [InlineData("[]")]
    public async Task Quality_that_is_not_an_object_is_refused_by_name_and_leaves_the_run_open(string json)
    {
        var surface = new FakeDeliverySurfaceLifecycle();

        var refused = await Assert.ThrowsAsync<McpException>(() =>
            new SurfaceToolsUnderTest(surface).FinishRun.FinishRunAsync(Worktree, "run-1", "done", quality: Element(json), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("quality", refused.Message, StringComparison.Ordinal);
        Assert.Empty(surface.Calls);
    }

    [Fact]
    public async Task Update_stage_maps_its_links_scenarios_and_monitoring()
    {
        var surface = new FakeDeliverySurfaceLifecycle();

        var updated = await new SurfaceToolsUnderTest(surface).UpdateStage.UpdateStageAsync(
            Worktree,
            "run-1",
            stageIndex: 2,
            status: "done",
            output: "Eight tools published.",
            links: [new StageLinkInput("Harness", "http://localhost:5001", "The app under test")],
            scenarios: [new ScenarioInput("tools/list", "passed", "Eight names present", ["evidence/list.json"])],
            monitoring: new MonitoringInput("No errors", ["One warning, pre-existing"]),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, updated.StageIndex);
        Assert.Equal("done", updated.Status);

        // The count the adapter answered with, not one this layer derived. A
        // stage re-run after requested changes reads as a second pass, and that
        // is the adapter's to say.
        Assert.Equal(2, updated.DoneCount);

        var link = Assert.Single(surface.Links!);
        Assert.Equal("Harness", link.Label);
        Assert.Equal("http://localhost:5001", link.Url);

        var scenario = Assert.Single(surface.Scenarios!);
        Assert.Equal("tools/list", scenario.Name);
        Assert.Equal("passed", scenario.Status);
        Assert.Equal(["evidence/list.json"], scenario.Evidence);

        Assert.Equal("No errors", surface.Monitoring!.Summary);
    }

    /// <summary>The scenario page parts a verify stage ran (BL2) reach the port as
    /// sent, one per part.</summary>
    [Fact]
    public async Task Update_stage_passes_the_verify_evidence_through_per_part()
    {
        var surface = new FakeDeliverySurfaceLifecycle();

        await new SurfaceToolsUnderTest(surface).UpdateStage.UpdateStageAsync(
            Worktree,
            "run-1",
            stageIndex: 5,
            status: "done",
            evidence:
            [
                new EvidenceInput("set-up-and-fill-the-backlog", "statuses-are-set-up", "passed", "2026-10-07T08:30:00Z"),
                new EvidenceInput("set-up-and-fill-the-backlog", "an-item-is-moved", "failed", "2026-10-07T08:30:00Z")
            ],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                new DeliveryScenarioEvidence("set-up-and-fill-the-backlog", "statuses-are-set-up", "passed", "2026-10-07T08:30:00Z"),
                new DeliveryScenarioEvidence("set-up-and-fill-the-backlog", "an-item-is-moved", "failed", "2026-10-07T08:30:00Z")
            ],
            surface.Evidence);
    }

    /// <summary>
    /// Absent stays absent. The port reads a null list as "this call says nothing
    /// about links" and an empty one as "there are none", so a stage updated for
    /// its status alone must not arrive carrying an empty list that erases what
    /// an earlier call set.
    /// </summary>
    [Fact]
    public async Task A_stage_updated_for_its_status_alone_says_nothing_about_the_rest()
    {
        var surface = new FakeDeliverySurfaceLifecycle();

        await new SurfaceToolsUnderTest(surface).UpdateStage.UpdateStageAsync(
            Worktree,
            "run-1",
            stageIndex: 0,
            status: "in_progress",
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(surface.Links);
        Assert.Null(surface.Scenarios);
        Assert.Null(surface.Monitoring);
        Assert.Null(surface.Evidence);
    }

    [Fact]
    public async Task The_writes_that_answer_nothing_still_reach_their_operation()
    {
        var surface = new FakeDeliverySurfaceLifecycle();
        var tools = new SurfaceToolsUnderTest(surface);

        await tools.RecordPrompt.RecordPromptAsync(Worktree, "run-1", "Expose the surface", cancellationToken: TestContext.Current.CancellationToken);
        await tools.SetRunContext.SetRunContextAsync(Worktree, "run-1", approval: "approved", cancellationToken: TestContext.Current.CancellationToken);
        await tools.FinishRun.FinishRunAsync(Worktree, "run-1", "done", "Eight tools published.", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                DeliverySurfaceOperations.RecordPrompt,
                DeliverySurfaceOperations.SetRunContext,
                DeliverySurfaceOperations.FinishRun
            ],
            surface.Calls);

        Assert.Equal("done", surface.Status);

        // Only what it was given. set_run_context writes the fields supplied and
        // leaves the rest, so a call recording an approval must not arrive with a
        // change kind of this layer's invention.
        Assert.Null(surface.ChangeKind);
    }

    /// <summary>
    /// The Reporting Contract's run context and a stage's execution reach the port as
    /// the objects they were sent, key for key — the port keeps them for the pane and
    /// this layer has no opinion about what is in them.
    /// </summary>
    [Fact]
    public async Task A_run_context_and_an_execution_reach_the_port_as_sent()
    {
        var surface = new FakeDeliverySurfaceLifecycle();
        var tools = new SurfaceToolsUnderTest(surface);

        await tools.SetRunContext.SetRunContextAsync(Worktree, "run-1", runContext: Element(RunContextJson), cancellationToken: TestContext.Current.CancellationToken);
        await tools.UpdateStage.UpdateStageAsync(Worktree, "run-1", 2, "in_progress", execution: Element(ExecutionJson), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(RunContextJson), surface.RunContext));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(ExecutionJson), surface.Execution));
    }

    /// <summary>
    /// Absent and an explicit JSON null are the same answer: this call says nothing
    /// about it. Either one handed on as an object would replace what an earlier call
    /// kept.
    /// </summary>
    [Fact]
    public async Task A_run_context_or_execution_left_out_or_null_hands_the_port_none()
    {
        var surface = new FakeDeliverySurfaceLifecycle();
        var tools = new SurfaceToolsUnderTest(surface);

        await tools.SetRunContext.SetRunContextAsync(Worktree, "run-1", runContext: Element("null"), cancellationToken: TestContext.Current.CancellationToken);
        await tools.UpdateStage.UpdateStageAsync(Worktree, "run-1", 0, "done", execution: Element("null"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(surface.RunContext);
        Assert.Null(surface.Execution);

        await tools.SetRunContext.SetRunContextAsync(Worktree, "run-1", approval: "approved", cancellationToken: TestContext.Current.CancellationToken);
        await tools.UpdateStage.UpdateStageAsync(Worktree, "run-1", 0, "done", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(surface.RunContext);
        Assert.Null(surface.Execution);
    }

    /// <summary>
    /// Anything but an object is refused by name, before the port is reached, and as
    /// the one exception whose message the SDK hands the client — any other comes back
    /// as "an error occurred", which a model cannot act on.
    /// </summary>
    [Theory]
    [InlineData("\"delegate\"")]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("[{\"mode\":\"delegate\"}]")]
    public async Task A_run_context_or_execution_that_is_not_an_object_is_refused_by_name(string json)
    {
        var surface = new FakeDeliverySurfaceLifecycle();
        var tools = new SurfaceToolsUnderTest(surface);

        var context = await Assert.ThrowsAsync<McpException>(() =>
            tools.SetRunContext.SetRunContextAsync(Worktree, "run-1", runContext: Element(json), cancellationToken: TestContext.Current.CancellationToken));
        var execution = await Assert.ThrowsAsync<McpException>(() =>
            tools.UpdateStage.UpdateStageAsync(Worktree, "run-1", 0, "done", execution: Element(json), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("runContext", context.Message, StringComparison.Ordinal);
        Assert.Contains("object", context.Message, StringComparison.Ordinal);
        Assert.Contains("execution", execution.Message, StringComparison.Ordinal);
        Assert.Contains("object", execution.Message, StringComparison.Ordinal);
        Assert.Empty(surface.Calls);
    }

    /// <summary>
    /// A string holding the JSON text of an object is that object — agents send a
    /// structured argument that way often enough that refusing it would cost a run
    /// its record over a quoting choice. A string holding anything else is still
    /// refused, by the case above.
    /// </summary>
    [Fact]
    public async Task A_run_context_or_execution_sent_as_JSON_text_reaches_the_port_as_the_object()
    {
        var surface = new FakeDeliverySurfaceLifecycle();
        var tools = new SurfaceToolsUnderTest(surface);

        await tools.SetRunContext.SetRunContextAsync(Worktree, "run-1", runContext: JsonSerializer.SerializeToElement(RunContextJson), cancellationToken: TestContext.Current.CancellationToken);
        await tools.UpdateStage.UpdateStageAsync(Worktree, "run-1", 2, "in_progress", execution: JsonSerializer.SerializeToElement(ExecutionJson), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(RunContextJson), surface.RunContext));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(ExecutionJson), surface.Execution));
    }

    [Fact]
    public async Task Get_run_carries_the_run_context_and_each_stage_execution_as_objects()
    {
        var surface = new FakeDeliverySurfaceLifecycle(
            run: Runs.SurfaceRun(stages:
                [
                    new DeliveryRunStage("Implementation", "in_progress", null, 0) { Execution = ExecutionJson },
                    new DeliveryRunStage("Verify", "pending", null, 0)
                ]) with { RunContext = RunContextJson });

        var run = await new SurfaceToolsUnderTest(surface).GetRun.GetRunAsync(Worktree, "run-1", TestContext.Current.CancellationToken);

        Assert.NotNull(run);
        Assert.Equal(JsonValueKind.Object, run.RunContext!.Value.ValueKind);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(RunContextJson), JsonNode.Parse(run.RunContext.Value.GetRawText())));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(ExecutionJson), JsonNode.Parse(run.Stages[0].Execution!.Value.GetRawText())));
        Assert.Null(run.Stages[1].Execution);

        // On the wire as objects under the contract's keys, not as strings of JSON a
        // caller would have to parse a second time.
        var wire = JsonSerializer.SerializeToNode(run, JsonSerializerOptions.Web)!;

        Assert.IsType<JsonObject>(wire["runContext"]);
        Assert.IsType<JsonObject>(wire["stages"]![0]!["execution"]);
    }

    [Fact]
    public async Task Get_run_carries_each_stage_output_under_the_key_output()
    {
        var surface = new FakeDeliverySurfaceLifecycle(run: Runs.SurfaceRun(stages: ReportedStages));

        var run = await new SurfaceToolsUnderTest(surface).GetRun.GetRunAsync(Worktree, "run-1", TestContext.Current.CancellationToken);

        var wire = JsonSerializer.SerializeToNode(run, JsonSerializerOptions.Web)!["stages"]!;
        Assert.Equal("Trace at\n.evidence/publish/abc1234/trace.json", wire[0]!["output"]?.GetValue<string>());
        Assert.Null(wire[1]!["output"]);
    }

    [Fact]
    public async Task List_runs_carries_each_stage_output_of_every_run()
    {
        var surface = new FakeDeliverySurfaceLifecycle(runs: [Runs.SurfaceRun("run-1", stages: ReportedStages), Runs.SurfaceRun("run-2", stages: ReportedStages)]);

        var listed = await new SurfaceToolsUnderTest(surface).ListRuns.ListRunsAsync(Worktree, TestContext.Current.CancellationToken);

        Assert.Equal(
            ["Trace at\n.evidence/publish/abc1234/trace.json", null, "Trace at\n.evidence/publish/abc1234/trace.json", null],
            listed.Runs.SelectMany(run => run.Stages).Select(stage => stage.Output));
    }

    private static readonly IReadOnlyList<DeliveryRunStage> ReportedStages =
    [
        new DeliveryRunStage("Spec Check", "done", null, 1) { Output = "Trace at\n.evidence/publish/abc1234/trace.json" },
        new DeliveryRunStage("Ready", "pending", null, 0)
    ];

    [Fact]
    public async Task Get_run_carries_the_gate_decision_the_answer_chosen_and_the_follow_up_entry()
    {
        var followUp = Guid.Parse("8d2b7c1e-55aa-4f0e-9b3c-2a9f0c7e1d44");
        var decidedAt = new DateTimeOffset(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);
        var surface = new FakeDeliverySurfaceLifecycle(
            run: Runs.SurfaceRun() with { Approval = new DeliveryRunApproval("approved", "Add the screenshot", decidedAt, "approve-follow-up", followUp) });

        var run = await new SurfaceToolsUnderTest(surface).GetRun.GetRunAsync(Worktree, "run-1", TestContext.Current.CancellationToken);

        var wire = JsonSerializer.SerializeToNode(run, JsonSerializerOptions.Web)!["approval"]!;
        Assert.Equal("approved", wire["decision"]!.GetValue<string>());
        Assert.Equal("Add the screenshot", wire["note"]!.GetValue<string>());
        Assert.Equal("approve-follow-up", wire["choice"]!.GetValue<string>());
        Assert.Equal(followUp, wire["followUpEntryId"]!.GetValue<Guid>());
        Assert.Equal(decidedAt, wire["decidedAt"]!.GetValue<DateTimeOffset>());
    }

    [Fact]
    public async Task Get_run_reads_a_run_with_no_gate_decision_as_no_approval()
    {
        var surface = new FakeDeliverySurfaceLifecycle(run: Runs.SurfaceRun());

        var run = await new SurfaceToolsUnderTest(surface).GetRun.GetRunAsync(Worktree, "run-1", TestContext.Current.CancellationToken);

        Assert.Null(run!.Approval);
    }

    [Fact]
    public async Task List_runs_reads_a_run_without_either_as_null()
    {
        var surface = new FakeDeliverySurfaceLifecycle(runs: [Runs.SurfaceRun("run-1")]);

        var listed = await new SurfaceToolsUnderTest(surface).ListRuns.ListRunsAsync(Worktree, TestContext.Current.CancellationToken);

        Assert.Null(listed.Runs[0].RunContext);
        Assert.All(listed.Runs[0].Stages, stage => Assert.Null(stage.Execution));
    }

    private const string RunContextJson = """
        {
          "phases": { "flow-code": { "phase-implement": { "mode": "delegate", "agent": "csharp-coding:coding", "model": "opus", "effort": null } } },
          "tracker": { "kind": "github" },
          "gates": ["personal-validation"]
        }
        """;

    private const string ExecutionJson = """
        { "mode": "delegate", "agent": "csharp-coding:coding", "model": "opus", "runs": [{ "agent": "csharp-coding:coding", "slice": "backend" }] }
        """;

    private static JsonElement Element(string json) => JsonElement.Parse(json).Clone();

    [Fact]
    public async Task List_runs_projects_every_run_and_counts_them()
    {
        var surface = new FakeDeliverySurfaceLifecycle(runs: [Runs.SurfaceRun("run-1"), Runs.SurfaceRun("run-2", status: "done")]);

        var listed = await new SurfaceToolsUnderTest(surface).ListRuns.ListRunsAsync(Worktree, TestContext.Current.CancellationToken);

        Assert.Equal(Worktree, listed.Worktree);
        Assert.Equal(2, listed.Count);
        Assert.Equal(["run-1", "run-2"], listed.Runs.Select(run => run.Id));

        Assert.True(listed.Runs[0].InProgress);
        Assert.False(listed.Runs[1].InProgress);
    }

    [Fact]
    public async Task Get_run_projects_the_run_and_its_stages()
    {
        var surface = new FakeDeliverySurfaceLifecycle(
            run: Runs.SurfaceRun(
                stages: [new DeliveryRunStage("Scope Discovery", "done", 1200, 1), new DeliveryRunStage("Implementation", "in_progress", null, 0)],
                sessionIds: ["session-1"]));

        var run = await new SurfaceToolsUnderTest(surface).GetRun.GetRunAsync(Worktree, "run-1", TestContext.Current.CancellationToken);

        Assert.NotNull(run);
        Assert.Equal("flow-code", run.SkillId);
        Assert.Equal("new-functionality", run.ChangeKind);
        Assert.Equal(["session-1"], run.SessionIds);

        Assert.Equal(["Scope Discovery", "Implementation"], run.Stages.Select(stage => stage.Name));
        Assert.Equal(1200, run.Stages[0].DurationMs);
        Assert.Null(run.Stages[1].DurationMs);
    }

    /// <summary>
    /// An absent run is an answer rather than a failure — it is how a caller
    /// checks before reattaching, and a throw would make "no run yet" look like a
    /// broken surface.
    /// </summary>
    [Fact]
    public async Task Get_run_answers_with_nothing_for_a_run_the_worktree_does_not_have()
    {
        var surface = new FakeDeliverySurfaceLifecycle();

        var run = await new SurfaceToolsUnderTest(surface).GetRun.GetRunAsync(Worktree, "run-nobody-started", TestContext.Current.CancellationToken);

        Assert.Null(run);
        Assert.Equal("run-nobody-started", surface.RunId);
    }
}
