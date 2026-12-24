using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Channel.Mcp;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Channel.Mcp.UnitTests;

/// <summary>
/// The hook telemetry a session forwards, against a fixture profile and fixture
/// transcripts.
/// <para>
/// Runs are started through <see cref="LocalDeliverySurfaceLifecycle"/> and read back
/// through <see cref="LocalDeliverySurfaceLifecycle.GetRunAsync"/> — the reader the pane
/// uses — for the reason <see cref="DeliverySurfaceLifecycleTests"/> gives: what
/// matters is what the row shows, not what the writer thinks it wrote.
/// </para>
/// </summary>
public sealed class DeliveryRunTelemetryTests : IDisposable
{
    private const string Session = "session-a";

    private static readonly string[] Stages = ["Scope Discovery", "Implementation", "Summary"];

    private readonly TemporaryDirectory _temp = new("backlog-delivery-telemetry-tests");

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 9, 23, 10, 0, 0, TimeSpan.Zero));

    private string Home => _temp.Combine("home");

    private string Worktree => _temp.Combine("worktree");

    private string Transcript => _temp.Combine("transcripts", $"{Session}.jsonl");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public DeliveryRunTelemetryTests()
    {
        Directory.CreateDirectory(Worktree);
        Directory.CreateDirectory(Path.GetDirectoryName(Transcript)!);
        File.WriteAllText(Transcript, string.Empty);
    }

    [Fact]
    public async Task A_tool_call_is_recorded_on_the_run_with_its_duration_category_and_stage()
    {
        var runId = await StartRunAsync(stageInProgress: 1);
        var telemetry = Telemetry();

        await telemetry.RecordAsync(Event("PreToolUse", tool: "Bash"), Ct);
        _clock.Advance(TimeSpan.FromMilliseconds(1500));
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Bash"), Ct);

        await telemetry.RecordAsync(Event("PreToolUse", tool: "mcp__plugin_qa_aspire__list_resources"), Ct);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        await telemetry.RecordAsync(Event("PostToolUse", tool: "mcp__plugin_qa_aspire__list_resources"), Ct);

        var run = await ReadAsync(runId);

        var shell = Assert.Single(run.InsightsByCategory, group => group.Name == "Shell");
        Assert.Equal(1, shell.Count);
        Assert.Equal(1500, shell.DurationMs);

        Assert.Contains(run.InsightsByCategory, group => group.Name == "QA (Playwright/Aspire)");
        Assert.Equal("plugin_qa_aspire", Assert.Single(run.InsightsByServer).Name);

        var recorded = (JsonObject)Document(runId)["insights"]![0]!;
        Assert.Equal(1, recorded["stageIndex"]!.GetValue<int>());
        Assert.Equal("Implementation", recorded["stageName"]!.GetValue<string>());
    }

    /// <summary>The forwarder posts from a detached sender, so events can arrive late and out of
    /// order: a call that carries the hook's own clock is timed from it, never from arrival, and
    /// leaves nothing queued for the next call of the same tool.</summary>
    [Fact]
    public async Task A_tool_call_stamped_by_the_hook_is_timed_from_its_stamps_not_its_arrival()
    {
        var runId = await StartRunAsync(stageInProgress: 1);
        var telemetry = Telemetry();
        var stamped = new JsonObject
        {
            ["backlog_started_at"] = "2026-09-23T10:00:00.000Z",
            ["backlog_at"] = "2026-09-23T10:00:00.250Z"
        };

        // It lands half a minute after it ended, with no PreToolUse before it.
        _clock.Advance(TimeSpan.FromSeconds(30));
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Edit", extra: stamped), Ct);

        // An unstamped pair afterwards is still paired with its own start.
        await telemetry.RecordAsync(Event("PreToolUse", tool: "Edit"), Ct);
        _clock.Advance(TimeSpan.FromMilliseconds(100));
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Edit"), Ct);

        var calls = ((JsonArray)Document(runId)["insights"]!).OfType<JsonObject>()
            .Where(entry => entry["kind"]!.GetValue<string>() == "tool")
            .ToList();

        Assert.Equal(2, calls.Count);
        Assert.Equal(250, calls[0]["durationMs"]!.GetValue<long>());
        Assert.Equal("2026-09-23T10:00:00.250Z", calls[0]["endedAt"]!.GetValue<string>());
        Assert.Equal(100, calls[1]["durationMs"]!.GetValue<long>());
    }

    [Fact]
    public async Task A_delegated_agent_is_recorded_beside_the_call_that_ran_it()
    {
        var runId = await StartRunAsync(stageInProgress: 0);
        var telemetry = Telemetry();

        await telemetry.RecordAsync(Event("PreToolUse", tool: "Agent"), Ct);
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Agent", input: new JsonObject { ["subagent_type"] = "Explore", ["model"] = "sonnet" }), Ct);

        var agent = ((JsonArray)Document(runId)["insights"]!).OfType<JsonObject>().Single(entry => entry["kind"]!.GetValue<string>() == "agent");

        Assert.Equal("Explore", agent["agentName"]!.GetValue<string>());
        Assert.Equal("sonnet", agent["model"]!.GetValue<string>());
        Assert.Equal("completed", agent["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_delegated_agent_carries_the_totals_its_response_reported()
    {
        var runId = await StartRunAsync(stageInProgress: 0);
        var telemetry = Telemetry();
        var response = new JsonObject
        {
            ["tool_response"] = new JsonObject { ["status"] = "completed", ["totalTokens"] = 52_000, ["totalToolUseCount"] = 33 }
        };

        await telemetry.RecordAsync(Event("PreToolUse", tool: "Agent"), Ct);
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Agent", input: new JsonObject { ["subagent_type"] = "qa:qa" }, extra: response), Ct);

        var agent = ((JsonArray)Document(runId)["insights"]!).OfType<JsonObject>().Single(entry => entry["kind"]!.GetValue<string>() == "agent");

        Assert.Equal(52_000, agent["totalTokens"]!.GetValue<long>());
        Assert.Equal(33, agent["totalToolCalls"]!.GetValue<int>());

        // And the reader hands them to the stage, one call per entry.
        var run = await ReadAsync(runId);
        var call = Assert.Single(run.Stages[0].SubAgentRuns);
        Assert.Equal("qa:qa", call.Agent);
        Assert.Equal(52_000, call.Tokens);
        Assert.Equal(33, call.ToolCalls);
        Assert.False(call.Failed);
    }

    [Fact]
    public async Task A_delegated_agent_without_totals_records_none()
    {
        var runId = await StartRunAsync(stageInProgress: 0);
        var telemetry = Telemetry();

        await telemetry.RecordAsync(Event("PreToolUse", tool: "Agent"), Ct);
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Agent", input: new JsonObject { ["subagent_type"] = "Explore" }), Ct);

        var agent = ((JsonArray)Document(runId)["insights"]!).OfType<JsonObject>().Single(entry => entry["kind"]!.GetValue<string>() == "agent");

        Assert.False(agent.ContainsKey("totalTokens"));
        Assert.False(agent.ContainsKey("totalToolCalls"));
    }

    /// <summary>A background agent's response says only that it was launched: what it moved is in
    /// its own transcript, and how long it ran is known when it stops.</summary>
    [Fact]
    public async Task A_background_agent_carries_what_its_own_transcript_shows()
    {
        var runId = await StartRunAsync(stageInProgress: 1);
        var telemetry = Telemetry();
        await telemetry.RecordAsync(Event("Stop"), Ct);

        await telemetry.RecordAsync(Event("PreToolUse", tool: "Agent"), Ct);
        await telemetry.RecordAsync(
            Event("PostToolUse", tool: "Agent", input: new JsonObject { ["subagent_type"] = "qa:qa" }, extra: Response("async_launched", "a1")), Ct);

        Append(SubAgentTranscript("a1"), Assistant("sub-1", input: 100, output: 10, cacheRead: 1_000, cacheWrite: 50));
        _clock.Advance(TimeSpan.FromSeconds(20));
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Bash"), Ct);

        Append(SubAgentTranscript("a1"), Assistant("sub-2", input: 200, output: 20, cacheRead: 2_000));
        Append(SubAgentTranscript("a2"), Assistant("other", input: 9_000, output: 9_000));
        _clock.Advance(TimeSpan.FromSeconds(40));
        await telemetry.RecordAsync(Event("SubagentStop", extra: new JsonObject { ["agent_id"] = "a1" }), Ct);

        var call = Assert.Single((await ReadAsync(runId)).Stages[1].SubAgentRuns);
        Assert.Equal("qa:qa", call.Agent);
        Assert.Equal(3_380, call.Tokens);
        Assert.Equal(60_000, call.DurationMs);
        Assert.Equal(_clock.GetUtcNow(), call.EndedAt);
    }

    /// <summary>A finished agent's response states the size of its last request, not the sum of
    /// all of them, so the transcript's figure stands where there is one.</summary>
    [Fact]
    public async Task A_finished_agents_transcript_outranks_the_total_its_response_states()
    {
        var runId = await StartRunAsync(stageInProgress: 1);
        var telemetry = Telemetry();
        await telemetry.RecordAsync(Event("Stop"), Ct);

        Append(SubAgentTranscript("a1"), Assistant("sub-1", input: 100, output: 10, cacheRead: 1_000));
        Append(SubAgentTranscript("a1"), Assistant("sub-2", input: 200, output: 20, cacheRead: 2_000));

        // The agent's stop lands before the call that ran it returns.
        await telemetry.RecordAsync(Event("SubagentStop", extra: new JsonObject { ["agent_id"] = "a1" }), Ct);
        var extra = Response("completed", "a1");
        extra["tool_response"]!["totalTokens"] = 2_220;
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Agent", input: new JsonObject { ["subagent_type"] = "qa:qa" }, extra: extra), Ct);

        Assert.Equal(3_330, Assert.Single((await ReadAsync(runId)).Stages[1].SubAgentRuns).Tokens);
    }

    [Fact]
    public async Task A_skill_that_forked_is_a_delegated_agent_and_one_that_ran_inline_is_not()
    {
        var runId = await StartRunAsync(stageInProgress: 1);
        var telemetry = Telemetry();
        await telemetry.RecordAsync(Event("Stop"), Ct);

        Append(SubAgentTranscript("a1"), Assistant("sub-1", input: 100, output: 10));
        await telemetry.RecordAsync(
            Event("PostToolUse", tool: "Skill", input: new JsonObject { ["skill"] = "delivery:phase-review" }, extra: Response("forked", "a1")), Ct);
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Skill", input: new JsonObject { ["skill"] = "devbook:validate" }), Ct);

        var call = Assert.Single((await ReadAsync(runId)).Stages[1].SubAgentRuns);
        Assert.Equal("delivery:phase-review", call.Agent);
        Assert.Equal(110, call.Tokens);
    }

    /// <summary>The senders are detached, so a short agent's stop can overtake its launch.</summary>
    [Fact]
    public async Task A_background_agents_stop_that_overtook_its_launch_still_ends_it()
    {
        var runId = await StartRunAsync(stageInProgress: 1);
        var telemetry = Telemetry();
        await telemetry.RecordAsync(Event("Stop"), Ct);
        var launched = _clock.GetUtcNow();

        await telemetry.RecordAsync(Event("SubagentStop", extra: Stamped(launched.AddSeconds(5), new() { ["agent_id"] = "a1" })), Ct);
        await telemetry.RecordAsync(
            Event("PostToolUse", tool: "Agent", input: new JsonObject { ["subagent_type"] = "qa:qa" }, extra: Stamped(launched, Response("async_launched", "a1"))), Ct);

        var call = Assert.Single((await ReadAsync(runId)).Stages[1].SubAgentRuns);
        Assert.Equal(5_000, call.DurationMs);
        Assert.Equal(launched.AddSeconds(5), call.EndedAt);
    }

    /// <summary>Continuing a stopped agent stops it again; the idle time between is not its work.</summary>
    [Theory]
    [InlineData("completed", 0)]
    [InlineData("async_launched", 10_000)]
    public async Task Only_a_background_agents_first_stop_moves_its_end(string status, long expected)
    {
        var runId = await StartRunAsync(stageInProgress: 1);
        var telemetry = Telemetry();
        await telemetry.RecordAsync(Event("Stop"), Ct);
        await telemetry.RecordAsync(
            Event("PostToolUse", tool: "Agent", input: new JsonObject { ["subagent_type"] = "qa:qa" }, extra: Response(status, "a1")), Ct);

        _clock.Advance(TimeSpan.FromSeconds(10));
        await telemetry.RecordAsync(Event("SubagentStop", extra: new JsonObject { ["agent_id"] = "a1" }), Ct);
        _clock.Advance(TimeSpan.FromMinutes(30));
        await telemetry.RecordAsync(Event("SubagentStop", extra: new JsonObject { ["agent_id"] = "a1" }), Ct);

        Assert.Equal(expected, Assert.Single((await ReadAsync(runId)).Stages[1].SubAgentRuns).DurationMs);
    }

    [Fact]
    public async Task A_forked_skill_carries_the_model_its_transcript_names_not_the_sessions()
    {
        var runId = await StartRunAsync(stageInProgress: 1);
        var telemetry = Telemetry();
        await telemetry.RecordAsync(Event("Stop"), Ct);
        Append(Transcript, Assistant("root-1", input: 1, output: 1, model: "claude-fable-5-2"));
        await telemetry.RecordAsync(Event("Stop"), Ct);

        Append(SubAgentTranscript("a1"), Assistant("sub-1", input: 100, output: 10, model: "claude-opus-5-6"));
        Append(SubAgentTranscript("a1"), Assistant("sub-2", input: 0, output: 0, model: "<synthetic>"));
        await telemetry.RecordAsync(
            Event("PostToolUse", tool: "Skill", input: new JsonObject { ["skill"] = "delivery:phase-review" }, extra: Response("forked", "a1")), Ct);

        Assert.Equal("claude-opus-5-6", Assert.Single((await ReadAsync(runId)).Stages[1].SubAgentRuns).Model);
    }

    /// <summary>An application restarted while an agent runs reads only the rest of its
    /// transcript, which must not shrink the total the call's response states.</summary>
    [Fact]
    public async Task A_transcript_joined_part_way_does_not_shrink_the_stated_total()
    {
        var runId = await StartRunAsync(stageInProgress: 1);
        Append(SubAgentTranscript("a1"), Assistant("sub-1", input: 50_000, output: 10));
        var telemetry = Telemetry();
        await telemetry.RecordAsync(Event("Stop"), Ct);

        Append(SubAgentTranscript("a1"), Assistant("sub-2", input: 3_000, output: 10));
        var extra = Response("completed", "a1");
        extra["tool_response"]!["totalTokens"] = 52_000;
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Agent", input: new JsonObject { ["subagent_type"] = "qa:qa" }, extra: extra), Ct);

        Assert.Equal(52_000, Assert.Single((await ReadAsync(runId)).Stages[1].SubAgentRuns).Tokens);
    }

    [Fact]
    public async Task Tokens_are_folded_from_the_transcripts_once_per_message()
    {
        var runId = await StartRunAsync(stageInProgress: 1);
        var telemetry = Telemetry();

        // What was said before the run is not the run's: the first event only places
        // the cursor.
        Append(Transcript, Assistant("msg-before", input: 9_000, output: 9_000));
        await telemetry.RecordAsync(Event("Stop"), Ct);

        // One message written as two lines — one per content block, each repeating the
        // usage — then a second message; and a sub-agent's file beside the session.
        Append(Transcript, Assistant("msg-1", input: 100, output: 10, cacheRead: 1_000, cacheWrite: 50));
        Append(Transcript, Assistant("msg-1", input: 100, output: 10, cacheRead: 1_000, cacheWrite: 50));
        Append(Transcript, Assistant("msg-2", input: 200, output: 20, cacheRead: 2_000, cacheWrite: 0));

        var subAgent = _temp.Combine("transcripts", Session, "subagents", "agent-1.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(subAgent)!);
        Append(subAgent, Assistant("msg-sub", input: 7, output: 3, model: "claude-sonnet-5"));

        await telemetry.RecordAsync(Event("Stop"), Ct);

        var run = await ReadAsync(runId);
        var usage = run.TokenUsage!;

        Assert.Equal(3, usage.Total.ModelCalls);
        Assert.Equal(307, usage.Total.InputTokens);
        Assert.Equal(33, usage.Total.OutputTokens);
        Assert.Equal(3_000, usage.Total.CacheReadTokens);
        Assert.Equal(50, usage.Total.CacheWriteTokens);

        Assert.Equal(1, usage.SubAgent.ModelCalls);
        Assert.Equal(7, usage.SubAgent.InputTokens);

        var stage = Assert.Single(usage.ByStage);
        Assert.Equal("Implementation", stage.StageName);
        Assert.Equal(3, stage.Total.ModelCalls);

        Assert.Equal(["claude-opus-5-5", "claude-sonnet-5"], usage.Models);

        // The gauge is the root's last prompt, cached or not; sub-agents run their own.
        Assert.Equal(2_200, run.Context!.CurrentTokens);
        Assert.Equal(1_000_000, run.Context.TokenLimit);
        Assert.Equal(2_200, run.Context.PeakTokens);

        // And nothing is counted twice when the next event arrives with nothing new.
        await telemetry.RecordAsync(Event("Stop"), Ct);
        Assert.Equal(3, (await ReadAsync(runId)).TokenUsage!.Total.ModelCalls);
    }

    [Fact]
    public async Task A_line_still_being_written_waits_for_the_next_event()
    {
        var runId = await StartRunAsync(stageInProgress: 0);
        var telemetry = Telemetry();

        await telemetry.RecordAsync(Event("Stop"), Ct);

        var line = Assistant("msg-1", input: 5, output: 5);
        File.AppendAllText(Transcript, line[..10]);
        await telemetry.RecordAsync(Event("Stop"), Ct);
        Assert.Null((await ReadAsync(runId)).TokenUsage);

        File.AppendAllText(Transcript, line[10..] + "\n");
        await telemetry.RecordAsync(Event("Stop"), Ct);
        Assert.Equal(1, (await ReadAsync(runId)).TokenUsage!.Total.ModelCalls);
    }

    [Fact]
    public async Task A_session_with_no_run_records_nothing_and_a_later_run_does_not_absorb_its_past()
    {
        var telemetry = Telemetry();

        Append(Transcript, Assistant("msg-before", input: 9_000, output: 9_000));
        await telemetry.RecordAsync(Event("PreToolUse", tool: "Bash"), Ct);
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Bash"), Ct);

        Assert.False(Directory.Exists(Path.Combine(Home, "backlog")));

        var runId = await StartRunAsync(stageInProgress: 0);
        Append(Transcript, Assistant("msg-after", input: 1, output: 1));
        await telemetry.RecordAsync(Event("Stop"), Ct);

        Assert.Equal(1, (await ReadAsync(runId)).TokenUsage!.Total.ModelCalls);
    }

    [Fact]
    public async Task Another_sessions_run_is_left_alone()
    {
        var runId = await StartRunAsync(stageInProgress: 0, sessionId: "session-b");
        var telemetry = Telemetry();

        await telemetry.RecordAsync(Event("PostToolUse", tool: "Bash"), Ct);

        Assert.Null(Document(runId)["insights"]);
        Assert.DoesNotContain(Session, (await ReadAsync(runId)).SessionIds);
    }

    [Fact]
    public async Task A_run_with_no_session_yet_is_adopted_by_the_first_one_that_reports()
    {
        var runId = await StartRunAsync(stageInProgress: 0, sessionId: null);
        var telemetry = Telemetry();

        await telemetry.RecordAsync(Event("PostToolUse", tool: "Edit"), Ct);

        var run = await ReadAsync(runId);
        Assert.Equal([Session], run.SessionIds);
        Assert.Equal("Edit", Assert.Single(run.InsightsByCategory).Name);
    }

    [Fact]
    public async Task A_session_in_a_subfolder_reports_to_the_worktree_above_it()
    {
        var runId = await StartRunAsync(stageInProgress: 0);
        var telemetry = Telemetry();

        await telemetry.RecordAsync(Event("PostToolUse", tool: "Bash", cwd: Path.Combine(Worktree, "src", "App")), Ct);

        Assert.Single((await ReadAsync(runId)).InsightsByCategory);
    }

    [Fact]
    public async Task A_finished_run_takes_no_more_telemetry()
    {
        var runId = await StartRunAsync(stageInProgress: 0);
        var telemetry = Telemetry();

        await telemetry.RecordAsync(Event("PostToolUse", tool: "Bash"), Ct);
        await Lifecycle().FinishRunAsync(Worktree, runId, "done", cancellationToken: Ct);
        await telemetry.RecordAsync(Event("PostToolUse", tool: "Bash"), Ct);

        Assert.Equal(1, Assert.Single((await ReadAsync(runId)).InsightsByCategory).Count);
    }

    [Fact]
    public async Task A_compaction_is_counted_on_the_run()
    {
        var runId = await StartRunAsync(stageInProgress: 0);
        var telemetry = Telemetry();

        await telemetry.RecordAsync(Event("PreCompact", extra: new JsonObject { ["trigger"] = "auto" }), Ct);
        await telemetry.RecordAsync(Event("PreCompact", extra: new JsonObject { ["trigger"] = "manual" }), Ct);

        var compactions = (JsonArray)Document(runId)["context"]!["compactions"]!;

        Assert.Equal(["threshold", "manual"], compactions.Select(entry => entry!["reason"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Hook_telemetry_and_the_lifecycle_never_lose_each_others_writes()
    {
        var runId = await StartRunAsync(stageInProgress: 0);
        var telemetry = Telemetry();
        var lifecycle = Lifecycle();

        // Both read the whole document, change their part and write it back whole: the
        // collision a shared gate per run file exists to prevent.
        var hooks = Enumerable.Range(0, 20).Select(_ => telemetry.RecordAsync(Event("PostToolUse", tool: "Bash"), Ct));
        var prompts = Enumerable.Range(0, 20).Select(pass => lifecycle.RecordPromptAsync(Worktree, runId, $"Prompt {pass}", cancellationToken: Ct));

        await Task.WhenAll(hooks.Concat(prompts));

        var document = Document(runId);
        Assert.Equal(20, ((JsonArray)document["insights"]!).Count);
        Assert.Equal(20, ((JsonArray)document["promptHistory"]!).Count);
    }

    [Fact]
    public async Task Malformed_events_are_recorded_as_nothing()
    {
        var runId = await StartRunAsync(stageInProgress: 0);
        var telemetry = Telemetry();

        await telemetry.RecordAsync(JsonElement.Parse("[]"), Ct);
        await telemetry.RecordAsync(JsonElement.Parse("""{"hook_event_name": 7}"""), Ct);
        await telemetry.RecordAsync(Event("Stop", transcript: _temp.Combine("missing.jsonl")), Ct);

        Assert.Null(Document(runId)["insights"]);
    }

    [Theory]
    [InlineData("Bash", "Shell")]
    [InlineData("PowerShell", "Shell")]
    [InlineData("Edit", "Edit")]
    [InlineData("Write", "Edit")]
    [InlineData("Read", "Read")]
    [InlineData("mcp__plugin_qa_playwright__browser_click", "QA (Playwright/Aspire)")]
    [InlineData("mcp__backlog__list_sessions", "MCP tool")]
    [InlineData("Agent", "Agent tasks")]
    [InlineData("Skill", "Agent tasks")]
    [InlineData("Artifact", "Other")]
    public void Tools_fall_into_the_dashboards_categories(string tool, string category) =>
        Assert.Equal(category, DeliveryRunTelemetry.CategoryOf(tool));

    [Theory]
    [InlineData("claude-haiku-4-5-20251001", 200_000)]
    [InlineData("claude-opus-5-5", 1_000_000)]
    [InlineData("claude-sonnet-5[1m]", 1_000_000)]
    [InlineData("some-other-model", 200_000)]
    public void The_gauge_is_a_share_of_the_models_window(string model, long limit) =>
        Assert.Equal(limit, DeliveryRunTelemetry.TokenLimitFor(model));

    [Fact]
    public async Task The_endpoint_takes_a_json_object_and_refuses_anything_else()
    {
        var sink = new RecordingTelemetry();

        Assert.Equal(204, await Accept("""{"hook_event_name":"Stop"}""", sink));
        Assert.Equal("Stop", Assert.Single(sink.Events));

        Assert.Equal(400, await Accept("[]", sink));
        Assert.Equal(400, await Accept("not json", sink));
        Assert.Equal(413, await Accept(new string(' ', BacklogTelemetryEndpoint.MaxBodyBytes + 1), sink));
        Assert.Equal(413, await BacklogTelemetryEndpoint.AcceptAsync(new MemoryStream(), BacklogTelemetryEndpoint.MaxBodyBytes + 1L, sink, Ct));

        Assert.Single(sink.Events);
    }

    /// <summary>The route feeds the desktop's presence too (local ADR 0094 §8): a
    /// <c>UserPromptSubmit</c> it takes is that session's last prompt, whether or not a run
    /// is attributed to the session, and a body it refuses is no prompt.</summary>
    [Fact]
    public async Task The_endpoint_keeps_the_last_prompt_per_session_from_user_prompt_submit()
    {
        var sink = new RecordingTelemetry();
        var prompts = new SessionPrompts(_clock);

        Assert.Equal(204, await AcceptWithPrompts("""{"hook_event_name":"UserPromptSubmit","session_id":"s-1","prompt":"go"}""", sink, prompts));
        Assert.Equal(204, await AcceptWithPrompts("""{"hook_event_name":"Stop","session_id":"s-2"}""", sink, prompts));
        Assert.Equal(400, await AcceptWithPrompts("""[{"hook_event_name":"UserPromptSubmit","session_id":"s-3"}]""", sink, prompts));

        Assert.Equal(_clock.GetUtcNow(), prompts.LastPromptAt("s-1"));
        Assert.Null(prompts.LastPromptAt("s-2"));
        Assert.Null(prompts.LastPromptAt("s-3"));

        // The run attribution still gets every event it was given.
        Assert.Equal(["UserPromptSubmit", "Stop"], sink.Events);
    }

    private static Task<int> AcceptWithPrompts(string body, IDeliveryRunTelemetry sink, SessionPrompts prompts) =>
        BacklogTelemetryEndpoint.AcceptAsync(new MemoryStream(Encoding.UTF8.GetBytes(body)), null, sink, prompts, Ct);

    public void Dispose() => _temp.Dispose();

    private static Task<int> Accept(string body, IDeliveryRunTelemetry sink) =>
        BacklogTelemetryEndpoint.AcceptAsync(new MemoryStream(Encoding.UTF8.GetBytes(body)), null, sink, Ct);

    private DeliveryRunTelemetry Telemetry() => new(Home, _clock);

    private LocalDeliverySurfaceLifecycle Lifecycle() => new(Home, "machine-id", "DEV-TOWER");

    private async Task<string> StartRunAsync(int stageInProgress, string? sessionId = Session)
    {
        var lifecycle = Lifecycle();
        var started = Assert.IsType<Ok<DeliveryRunStarted>>((await lifecycle.StartRunAsync(Worktree, "flow-code", "Run", Stages, sessionId: sessionId, cancellationToken: Ct)).Value).Value;

        await lifecycle.UpdateStageAsync(Worktree, started.RunId, stageInProgress, "in_progress", cancellationToken: Ct);

        return started.RunId;
    }

    private async Task<DeliveryRun> ReadAsync(string runId) =>
        (await Lifecycle().GetRunAsync(Worktree, runId, Ct))!;

    private JsonObject Document(string runId)
    {
        var path = Path.Combine(Home, "backlog", DeliveryRunWorktrees.KeyOf(Worktree)!, "runs", $"{runId}.json");

        return (JsonObject)JsonNode.Parse(File.ReadAllText(path))!;
    }

    private JsonElement Event(
        string name,
        string? tool = null,
        JsonObject? input = null,
        string? cwd = null,
        string? transcript = null,
        JsonObject? extra = null)
    {
        var payload = new JsonObject
        {
            ["hook_event_name"] = name,
            ["session_id"] = Session,
            ["cwd"] = cwd ?? Worktree,
            ["transcript_path"] = transcript ?? Transcript
        };

        if (tool is not null) payload["tool_name"] = tool;
        if (input is not null) payload["tool_input"] = input;

        foreach (var (key, value) in extra ?? [])
        {
            payload[key] = value?.DeepClone();
        }

        return JsonElement.Parse(payload.ToJsonString());
    }

    private static string Assistant(
        string id,
        long input,
        long output,
        long cacheRead = 0,
        long cacheWrite = 0,
        string model = "claude-opus-5-5") =>
        new JsonObject
        {
            ["type"] = "assistant",
            ["message"] = new JsonObject
            {
                ["id"] = id,
                ["model"] = model,
                ["usage"] = new JsonObject
                {
                    ["input_tokens"] = input,
                    ["output_tokens"] = output,
                    ["cache_read_input_tokens"] = cacheRead,
                    ["cache_creation_input_tokens"] = cacheWrite
                }
            }
        }.ToJsonString();

    private static JsonObject Response(string status, string agentId) =>
        new() { ["tool_response"] = new JsonObject { ["status"] = status, ["agentId"] = agentId } };

    private static JsonObject Stamped(DateTimeOffset at, JsonObject extra)
    {
        extra["backlog_at"] = at.ToString("O");
        return extra;
    }

    private string SubAgentTranscript(string agentId)
    {
        var file = _temp.Combine("transcripts", Session, "subagents", $"agent-{agentId}.jsonl");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return file;
    }

    private static void Append(string file, string line) => File.AppendAllText(file, line + "\n");
}
