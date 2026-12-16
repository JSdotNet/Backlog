using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Factory.Shipping;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// Backlog's answer to <c>delivery.sequencer@1</c> (local ADR 0081 §4 and §5): what a run pins
/// at the start, the edges it takes and the entry it moves, and who answers a gate — the person
/// on the run's record, the session's chat, or at Factory and Dark the stand-in — with
/// <c>{ pending: true }</c> while nobody has.
/// </summary>
public sealed class FactorySequencingTests
{
    private const string Alias = "example";
    private const string Repository = "JSdotNet/Example";
    private const string Worktree = @"D:\Repos\Example";

    private static readonly Guid Entry = Guid.Parse("03fa6d39-a956-44ab-9868-49fe0102af9b");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeConfigurations _configurations = new();
    private readonly FakeAutonomy _autonomy = new();
    private readonly InMemoryRunStore _runs = new();
    private readonly FakeWorkspace _workspace = new();
    private readonly FakeRunRecords _records = new();
    private readonly FakeEntries _entries = new();
    private readonly FakeReviewer _reviewer = new();
    private readonly InMemoryPauses _pauses = new();
    private readonly FakeOpenPullRequests _openPullRequests = new() { Count = 0 };
    private readonly FakePauseNotices _pauseNotices = new();
    private readonly FactorySequencing _sequencing;

    public FactorySequencingTests()
    {
        _configurations.Hold(Alias, WithEntry(SequencerFixtures.DefaultLanes), commit: "c3");
        _sequencing = new FactorySequencing(
            _configurations, _autonomy, _runs, _workspace, _records, _entries, _reviewer, _time,
            new SequencerWaitOptions(TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1)),
            pauses: _pauses,
            openPullRequests: _openPullRequests,
            pauseNotices: _pauseNotices);
    }

    private static string WithEntry(string configuration)
    {
        var parsed = JsonNode.Parse(configuration)!.AsObject();
        parsed["entry"] = new JsonObject { ["onStart"] = "in-progress" };
        return parsed.ToJsonString();
    }

    private Task<JsonObject> StartAsync(string runId = "run-1") =>
        _sequencing.StartAsync(Worktree, runId, Repository, Alias, Alias, Entry, Cancellation);

    private async Task WalkToValidationAsync()
    {
        await StartAsync();
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);
        foreach (var (step, outcome) in new[]
        {
            ("implement", "built"), ("review", "clean"), ("build-test", "green"), ("verify", "passed"),
            ("spec-check", "aligned"), ("ready", "ready"),
        })
        {
            await _sequencing.CompleteStepAsync("run-1", step, outcome, null, null, Cancellation);
        }
    }

    private void AtLevel(AutonomyLevel level, AutonomySwitches? switches = null) =>
        _autonomy.Record = AutonomyRecord.Default(Alias) with { Level = level, Switches = switches ?? new AutonomySwitches() };

    private const string DarkCeiling = """{ "policy": { "autonomy.ceiling": "dark" } }""";

    [Fact]
    public async Task A_repository_the_merge_queue_paused_starts_no_run_but_a_pinned_run_reattaches()
    {
        await StartAsync("run-1");
        _pauses.Pause(new RepositoryPause(Repository, "main", 41, "main turned red.", _time.GetUtcNow()));

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() => StartAsync("run-2"));
        var reattached = await StartAsync("run-1");

        Assert.Equal("sequencer.repository_paused", refusal.Code);
        Assert.Contains("main turned red.", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("green again", refusal.Message, StringComparison.Ordinal);
        Assert.True(reattached["resumed"]!.GetValue<bool>());
    }

    // ------------------------------------------------------------------ the limits (§7)

    /// <summary>At Factory and Dark no run starts while the repository's open pull requests are
    /// at their limit, nor while the count cannot be read.</summary>
    [Theory]
    [InlineData(4, null)]
    [InlineData(5, "at its limit of 5")]
    [InlineData(7, "at its limit of 5")]
    [InlineData(null, "could not count")]
    public async Task At_factory_start_run_refuses_at_the_open_pull_requests_limit_or_an_unread_count(int? open, string? refused)
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        _openPullRequests.Count = open;

        if (refused is null)
        {
            Assert.Equal("factory", (await StartAsync())["level"]!.GetValue<string>());
            return;
        }

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() => StartAsync());

        Assert.Equal("sequencer.open_pull_requests", refusal.Code);
        Assert.Contains(refused, refusal.Message, StringComparison.Ordinal);
        Assert.Null(_runs.Find("run-1"));
    }

    /// <summary>The limit counts, beside the open pull requests, the repository's runs at
    /// Factory or Dark under way that have not opened theirs yet, so parallel starts cannot all
    /// pass it; a run that opened its pull request, finished, or stopped blocked no longer adds.</summary>
    [Fact]
    public async Task At_factory_runs_under_way_without_a_pull_request_count_toward_the_limit()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        _openPullRequests.Count = 3;

        await StartAsync("run-1");
        await StartAsync("run-2");
        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() => StartAsync("run-3"));
        Assert.Equal("sequencer.open_pull_requests", refusal.Code);
        Assert.Contains("2 runs under way", refusal.Message, StringComparison.Ordinal);

        var opened = _runs.Find("run-1")!;
        opened.PhaseOutcomes["phase-create-pr"] = "opened";
        _runs.Save(opened);
        _openPullRequests.Count = 4;
        await Assert.ThrowsAsync<SequencerRefusal>(() => StartAsync("run-3"));

        var blocked = _runs.Find("run-2")!;
        blocked.BlockedAt = _time.GetUtcNow();
        _runs.Save(blocked);

        Assert.Equal("factory", (await StartAsync("run-3"))["level"]!.GetValue<string>());
    }

    /// <summary>Below Factory the person drives every run: the count is not even read.</summary>
    [Fact]
    public async Task Below_factory_the_open_pull_requests_are_not_counted()
    {
        AtLevel(AutonomyLevel.Dark);
        _openPullRequests.Count = null;

        Assert.Equal("assisted", (await StartAsync())["level"]!.GetValue<string>());
        Assert.Equal(0, _openPullRequests.Asked);
    }

    [Fact]
    public async Task A_pinned_run_reattaches_at_the_open_pull_requests_limit()
    {
        AtLevel(AutonomyLevel.Dark);
        _workspace.StackConfig = DarkCeiling;
        await StartAsync();
        _openPullRequests.Count = 9;

        Assert.True((await StartAsync())["resumed"]!.GetValue<bool>());
    }

    /// <summary>Runs <paramref name="runId"/> from its start to a blocked report at Scope.</summary>
    private async Task BlockAsync(string runId)
    {
        await StartAsync(runId);
        await _sequencing.CompleteStepAsync(runId, "update-base", "updated", null, null, Cancellation);
        await _sequencing.CompleteStepAsync(runId, "scope", SequencerSteps.Blocked, "It could not go on.", null, Cancellation);
        _time.Advance(TimeSpan.FromMinutes(1));
    }

    /// <summary>At Factory and Dark the third run in a row that stops blocked pauses the
    /// repository with a critical notice; no run starts until the person resumes it.</summary>
    [Fact]
    public async Task At_factory_the_limits_failures_in_a_row_pause_the_repository_until_the_person_resumes_it()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;

        await BlockAsync("run-1");
        await BlockAsync("run-2");
        Assert.Null(_pauses.Find(Repository));

        await BlockAsync("run-3");

        var pause = _pauses.Find(Repository)!;
        Assert.Equal(PauseCause.FailuresInARow, pause.Cause);
        Assert.Equal(pause, Assert.Single(_pauseNotices.FailuresPaused));
        Assert.Equal(AutonomyLevel.Factory, _autonomy.Record.Level);

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() => StartAsync("run-4"));
        Assert.Equal("sequencer.repository_paused", refusal.Code);
        Assert.Contains("resumes it on the Factory map", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_failures_limit_is_the_records()
    {
        _autonomy.Record = AutonomyRecord.Default(Alias) with { Level = AutonomyLevel.Dark, Limits = new AutonomyLimits(PauseAfterFailures: 1) };
        _workspace.StackConfig = DarkCeiling;

        await BlockAsync("run-1");

        Assert.NotNull(_pauses.Find(Repository));
    }

    [Fact]
    public async Task Below_factory_failures_in_a_row_pause_nothing()
    {
        AtLevel(AutonomyLevel.Dark);

        foreach (var runId in new[] { "run-1", "run-2", "run-3", "run-4" }) await BlockAsync(runId);

        Assert.Null(_pauses.Find(Repository));
        Assert.Empty(_pauseNotices.FailuresPaused);
    }

    /// <summary>A run that ended done between two failures breaks the row.</summary>
    [Fact]
    public async Task A_run_that_finished_breaks_the_row()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        await BlockAsync("run-1");
        await BlockAsync("run-2");

        var done = _runs.Find("run-2")!;
        done.Done = true;
        done.DoneAt = _time.GetUtcNow();
        _runs.Save(done);
        _time.Advance(TimeSpan.FromMinutes(1));

        await BlockAsync("run-3");
        await BlockAsync("run-4");

        Assert.Null(_pauses.Find(Repository));

        await BlockAsync("run-5");

        Assert.NotNull(_pauses.Find(Repository));
    }

    /// <summary>A run that reported blocked and then moved on is no failure.</summary>
    [Fact]
    public async Task A_blocked_run_that_moved_on_is_no_failure()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        await StartAsync("run-1");
        await _sequencing.CompleteStepAsync("run-1", "update-base", SequencerSteps.Blocked, null, null, Cancellation);
        Assert.NotNull(_runs.Find("run-1")!.BlockedAt);

        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);

        Assert.Null(_runs.Find("run-1")!.BlockedAt);
        Assert.Null(_runs.Find("run-1")!.EndedAt);
    }

    /// <summary>The failures before the repository's last resume no longer count.</summary>
    [Fact]
    public async Task Only_failures_after_the_last_resume_count()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        await BlockAsync("run-1");
        await BlockAsync("run-2");
        await BlockAsync("run-3");
        _pauses.Resume(Repository, PauseCause.FailuresInARow, _time.GetUtcNow());
        _time.Advance(TimeSpan.FromMinutes(1));

        await BlockAsync("run-4");
        await BlockAsync("run-5");

        Assert.Null(_pauses.Find(Repository));

        await BlockAsync("run-6");

        Assert.NotNull(_pauses.Find(Repository));
    }

    /// <summary>Failures in a row on a repository a red target paused pause it for the failures
    /// too: the red target's pause goes beneath, so the person's Resume leaves it until the target
    /// is green.</summary>
    [Fact]
    public async Task A_failure_pauses_over_a_red_targets_pause_and_keeps_it_beneath()
    {
        AtLevel(AutonomyLevel.Factory);
        _autonomy.Record = _autonomy.Record with { Limits = new AutonomyLimits(PauseAfterFailures: 1) };
        _workspace.StackConfig = DarkCeiling;
        await StartAsync("run-1");
        _pauses.Pause(new RepositoryPause(Repository, "main", 41, "main turned red.", _time.GetUtcNow()));

        await _sequencing.CompleteStepAsync("run-1", "update-base", SequencerSteps.Blocked, null, null, Cancellation);

        var pause = _pauses.Find(Repository)!;
        Assert.Equal(PauseCause.FailuresInARow, pause.Cause);
        Assert.Equal(PauseCause.TargetRed, pause.Beneath!.Cause);
        Assert.Single(_pauseNotices.FailuresPaused);

        _pauses.Resume(Repository, PauseCause.FailuresInARow, _time.GetUtcNow());

        Assert.Equal(PauseCause.TargetRed, _pauses.Find(Repository)!.Cause);
    }

    /// <summary>Runs pinned below Factory never count toward the failures in a row: the person
    /// drove them. They neither add to the row nor break it.</summary>
    [Fact]
    public async Task Runs_pinned_below_factory_do_not_count_toward_the_failures_in_a_row()
    {
        _workspace.StackConfig = DarkCeiling;
        AtLevel(AutonomyLevel.Assisted);
        await BlockAsync("run-1");
        await BlockAsync("run-2");
        AtLevel(AutonomyLevel.Factory);

        await BlockAsync("run-3");
        await BlockAsync("run-4");

        Assert.Null(_pauses.Find(Repository));

        await BlockAsync("run-5");

        Assert.Equal(PauseCause.FailuresInARow, _pauses.Find(Repository)!.Cause);
        Assert.Contains("last 3 runs", _pauses.Find(Repository)!.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_configuration_answers_the_committed_file_its_commit_and_autonomy_or_null_for_none()
    {
        AtLevel(AutonomyLevel.Factory);

        var answer = (await _sequencing.GetConfigurationAsync(Alias, Cancellation))!;

        Assert.Equal(Alias, answer["configuration"]!.GetValue<string>());
        Assert.Equal("c3", answer["version"]!.GetValue<string>());
        Assert.Equal(["feature", "bug", "spec"], answer["lanes"]!.AsObject().Select(lane => lane.Key));
        Assert.Equal("in-progress", answer["entry"]!["onStart"]!.GetValue<string>());
        Assert.Equal("factory", answer["autonomy"]!["level"]!.GetValue<string>());
        Assert.Equal("10%", answer["autonomy"]!["switches"]!["spotCheck"]!.GetValue<string>());
        Assert.Null(await _sequencing.GetConfigurationAsync("unknown", Cancellation));
    }

    [Fact]
    public async Task A_committed_file_the_checker_refuses_or_one_unread_answers_none_and_starts_no_run()
    {
        var refused = JsonNode.Parse(SequencerFixtures.DefaultLanes)!.AsObject();
        refused["start"] = new JsonArray("scope");
        _configurations.Hold(Alias, refused.ToJsonString());

        Assert.Null(await _sequencing.GetConfigurationAsync(Alias, Cancellation));
        Assert.Equal("sequencer.configuration_refused", (await Assert.ThrowsAsync<SequencerRefusal>(() => StartAsync())).Code);

        _configurations.Reads[Alias] = new FactoryConfigurationRead(Alias, FactoryConfigurationSource.Unreadable, null, null, null, [], null, null, null);
        Assert.Null(await _sequencing.GetConfigurationAsync(Alias, Cancellation));
        Assert.Equal("sequencer.no_configuration", (await Assert.ThrowsAsync<SequencerRefusal>(() => StartAsync())).Code);
    }

    [Fact]
    public async Task Start_pins_the_version_target_branch_and_effective_level()
    {
        AtLevel(AutonomyLevel.Dark);
        _workspace.StackConfig = """{ "policy": { "autonomy.ceiling": "factory" } }""";

        var answer = await StartAsync();

        Assert.Equal("update-base", answer["step"]!.GetValue<string>());
        Assert.Equal(0, answer["stageIndex"]!.GetValue<int>());
        Assert.Equal("plan/factory", answer["targetBranch"]!.GetValue<string>());
        Assert.Equal("factory", answer["level"]!.GetValue<string>());
        Assert.False(answer["resumed"]!.GetValue<bool>());

        var run = _runs.Find("run-1")!;
        Assert.Equal("factory", run.Ceiling);
        Assert.Equal(Entry, run.EntryId);
        Assert.Equal(WithEntry(SequencerFixtures.DefaultLanes), run.Configuration);
    }

    [Fact]
    public async Task A_repository_without_a_ceiling_runs_at_assisted_at_most()
    {
        AtLevel(AutonomyLevel.Dark);

        Assert.Equal("assisted", (await StartAsync())["level"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_resumed_run_reattaches_to_what_it_pinned()
    {
        await StartAsync();
        _configurations.Hold(Alias, SequencerFixtures.EveryField, commit: "c4");
        _workspace.Branches = new("main", "main");

        var again = await StartAsync();

        Assert.True(again["resumed"]!.GetValue<bool>());
        Assert.Equal(WithEntry(SequencerFixtures.DefaultLanes), _runs.Find("run-1")!.Configuration);
        Assert.Equal("plan/factory", again["targetBranch"]!.GetValue<string>());
    }

    [Fact]
    public async Task Start_refuses_another_repositorys_configuration_and_a_repository_with_none()
    {
        Assert.Equal("sequencer.configuration_mismatch", (await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, "other", null, Cancellation))).Code);
        Assert.Equal("sequencer.no_configuration", (await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.StartAsync(Worktree, "run-2", "JSdotNet/None", "none", "none", null, Cancellation))).Code);
    }

    [Fact]
    public async Task Complete_step_takes_the_edge_moves_the_entry_once_and_answers_the_stage_index()
    {
        await StartAsync();

        var scope = await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        Assert.Equal("scope", scope["step"]!.GetValue<string>());
        Assert.Equal(1, scope["stageIndex"]!.GetValue<int>());

        var implement = await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);
        Assert.Equal("implement", implement["step"]!.GetValue<string>());
        Assert.Equal(2, implement["stageIndex"]!.GetValue<int>());
        Assert.Equal("feature", implement["lane"]!.GetValue<string>());

        await _sequencing.CompleteStepAsync("run-1", "implement", "built", null, null, Cancellation);

        Assert.Equal([(Entry, "in-progress")], _entries.Moves);
    }

    [Theory]
    [InlineData("new-functionality", "feature")]
    [InlineData("bug-fix", "bug")]
    [InlineData("defect", "bug")]
    public async Task Scope_without_a_kind_reads_the_kind_the_run_recorded(string changeKind, string lane)
    {
        _records.Record = _records.Record! with { ChangeKind = changeKind };
        await StartAsync();
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);

        var answer = await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, null, Cancellation);

        Assert.Equal(lane, answer["lane"]!.GetValue<string>());
    }

    [Fact]
    public async Task Next_step_is_safe_to_repeat_and_refuses_a_run_it_never_started()
    {
        await StartAsync();

        Assert.Equal("update-base", (await _sequencing.NextStepAsync("run-1", Cancellation))["step"]!.GetValue<string>());
        Assert.Equal("update-base", (await _sequencing.NextStepAsync("run-1", Cancellation))["step"]!.GetValue<string>());
        Assert.Equal("sequencer.unknown_run", (await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.NextStepAsync("run-9", Cancellation))).Code);
    }

    [Fact]
    public async Task Complete_step_answers_the_steps_it_passed_over_as_devbooks_sequencer_lists_them()
    {
        _configurations.Hold(Alias, SequencerFixtures.EveryField);
        await StartAsync();
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);

        var answer = await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);

        // The gate with its condition, the step its kind skips with its when; the reason stays
        // on the run for the map.
        Assert.Equal(
            """[{"step":"spec-approval","gate":"approval","condition":{"target":"default-branch"}},{"step":"plan","when":{"kinds":["create"]}}]""",
            answer["skipped"]!.ToJsonString());
        Assert.Equal(2, answer["skippedSoFar"]!.AsArray().Count);
        Assert.Equal("sliced", answer["mode"]!.GetValue<string>());
        Assert.NotNull(answer["together"]);
        // Each step of the pair keeps the sequencer's answer; Backlog's stage indexes sit beside it.
        Assert.Equal("[2,3]", answer["stageIndexes"]!.ToJsonString());
        Assert.Null(answer["together"]![0]!["stageIndex"]);
    }

    [Fact]
    public async Task Wait_gate_answers_pending_while_nobody_has_answered()
    {
        await WalkToValidationAsync();

        var answer = await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation);

        Assert.True(answer["pending"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("approved", "approve", "approve")]
    [InlineData("approved", "approve-follow-up", "approve")]
    [InlineData("rejected", "reject", "decline")]
    [InlineData("rejected", "revise", "revise")]
    [InlineData("approved", null, "approve")]
    [InlineData("rejected", null, "decline")]
    public async Task Wait_gate_maps_the_persons_answer_on_the_run(string approval, string? choice, string decision)
    {
        await WalkToValidationAsync();
        var followUp = choice == "approve-follow-up" ? Guid.NewGuid() : (Guid?)null;
        _time.Advance(TimeSpan.FromMinutes(1));
        _records.Record = _records.Record! with
        {
            Approval = new RunApproval(approval, "Looks right", _time.GetUtcNow(), choice, followUp),
        };

        var answer = await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation);

        Assert.Equal(decision, answer["decision"]!.GetValue<string>());
        Assert.Equal("person", answer["by"]!.GetValue<string>());
        Assert.Equal("Looks right", answer["note"]!.GetValue<string>());
        Assert.Equal(followUp?.ToString("D"), answer["followUpEntryId"]?.GetValue<string>());

        var next = await _sequencing.CompleteStepAsync("run-1", "personal-validation", decision, null, null, Cancellation);
        Assert.Equal(decision switch { "approve" => "create-pr", "revise" => "implement", _ => "summary" }, next["step"]!.GetValue<string>());
    }

    [Fact]
    public void An_answer_from_before_the_gate_or_a_stand_ins_echo_is_no_persons()
    {
        var reached = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

        Assert.Null(FactorySequencing.PersonAnswer(new RunApproval("approved", null, reached.AddMinutes(-1), null, null), reached));
        Assert.Null(FactorySequencing.PersonAnswer(new RunApproval("approved", "by: stand-in openai", reached.AddMinutes(1), null, null), reached));
        Assert.Null(FactorySequencing.PersonAnswer(new RunApproval("pending", null, reached.AddMinutes(1), null, null), reached));
        Assert.Null(FactorySequencing.PersonAnswer(null, reached));
        Assert.NotNull(FactorySequencing.PersonAnswer(new RunApproval("approved", null, reached.AddMinutes(1), null, null), reached));
    }

    [Fact]
    public async Task At_factory_the_stand_in_answers_once_the_merge_checks_pass_and_the_reviewer_approves()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        _reviewer.Answer = new StandInReview(true, "openai", "gpt-6", "Approved.", ChecksGreen: true);
        await WalkToValidationAsync();

        var answer = await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation);

        Assert.Equal("approve", answer["decision"]!.GetValue<string>());
        Assert.Equal("stand-in", answer["by"]!.GetValue<string>());
        Assert.Equal("openai", answer["provider"]!.GetValue<string>());
        Assert.Equal("gpt-6", answer["model"]!.GetValue<string>());
        Assert.Empty(_records.Recorded);
    }

    [Fact]
    public async Task At_factory_a_reviewer_waiting_on_the_drafts_checks_is_asked_again_only_after_a_while()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        _reviewer.Answer = new StandInReview(true, "openai", "gpt-6", null, ChecksGreen: null);
        await WalkToValidationAsync();

        Assert.True((await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation))["pending"]!.GetValue<bool>());
        Assert.True((await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation))["pending"]!.GetValue<bool>());
        Assert.Equal(1, _reviewer.Asked);

        _reviewer.Answer = _reviewer.Answer with { ChecksGreen = true };
        _time.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal("approve", (await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation))["decision"]!.GetValue<string>());
        Assert.Equal(2, _reviewer.Asked);
    }

    [Fact]
    public async Task At_factory_the_persons_answer_still_wins_over_the_stand_in()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        _reviewer.Answer = new StandInReview(true, "openai", "gpt-6", null, ChecksGreen: true);
        await WalkToValidationAsync();
        _time.Advance(TimeSpan.FromMinutes(1));
        _records.Record = _records.Record! with { Approval = new RunApproval("rejected", "No.", _time.GetUtcNow(), null, null) };

        var answer = await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation);

        Assert.Equal("decline", answer["decision"]!.GetValue<string>());
        Assert.Equal("person", answer["by"]!.GetValue<string>());
        Assert.Equal(0, _reviewer.Asked);
    }

    [Fact]
    public async Task At_factory_a_protected_path_waits_for_the_person_and_the_reviewer_is_never_asked()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        _workspace.Changed = ["infra/main.bicep"];
        _reviewer.Answer = new StandInReview(true, "openai", "gpt-6", null, ChecksGreen: true);
        await WalkToValidationAsync();

        var answer = await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation);

        Assert.True(answer["pending"]!.GetValue<bool>());
        Assert.Equal(0, _reviewer.Asked);
    }

    [Fact]
    public async Task At_factory_a_failing_merge_check_is_sent_back_by_the_stand_in()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        await StartAsync();
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "implement", "built", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "review", "clean", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "build-test", "red", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "verify", "passed", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "spec-check", "aligned", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "ready", "ready", null, null, Cancellation);

        var answer = await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation);

        Assert.Equal("revise", answer["decision"]!.GetValue<string>());
        Assert.Equal("stand-in", answer["by"]!.GetValue<string>());
        Assert.Contains("Build & Test reported red", answer["note"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task At_assisted_the_stand_in_is_never_asked()
    {
        AtLevel(AutonomyLevel.Assisted);
        _workspace.StackConfig = DarkCeiling;
        _reviewer.Answer = new StandInReview(true, "openai", "gpt-6", null, ChecksGreen: true);
        await WalkToValidationAsync();

        Assert.True((await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation))["pending"]!.GetValue<bool>());
        Assert.Equal(0, _reviewer.Asked);
    }

    [Fact]
    public async Task A_level_lowered_since_the_start_applies_at_the_next_gate_and_a_raised_one_does_not()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        _reviewer.Answer = new StandInReview(true, "openai", "gpt-6", null, ChecksGreen: true);
        await WalkToValidationAsync();
        AtLevel(AutonomyLevel.Assisted);

        Assert.True((await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation))["pending"]!.GetValue<bool>());

        // Started at Assisted and raised since: the run keeps what it pinned.
        AtLevel(AutonomyLevel.Assisted);
        await _sequencing.StartAsync(Worktree, "run-2", Repository, Alias, Alias, null, Cancellation);
        AtLevel(AutonomyLevel.Factory);
        Assert.Equal("assisted", _runs.Find("run-2")!.Level);
    }

    /// <summary>A lower level another device set later, merged in by replication, reaches a run
    /// in flight at its next gate as a lower made here does; a higher one pulled in never
    /// reaches a run, in flight or next (local ADR 0081 §1 and §3).</summary>
    [Fact]
    public async Task A_level_pulled_from_another_device_lowers_a_run_at_its_next_gate_and_never_raises_one()
    {
        var raisedAt = _time.GetUtcNow();
        _autonomy.Record = AutonomyRecord.Default(Alias) with { Level = AutonomyLevel.Factory, LevelSetAt = raisedAt, UpdatedAt = raisedAt, By = "Desk" };
        _workspace.StackConfig = DarkCeiling;
        _reviewer.Answer = new StandInReview(true, "openai", "gpt-6", null, ChecksGreen: true);
        await WalkToValidationAsync();

        var loweredAt = raisedAt.AddMinutes(5);
        _autonomy.Record = AutonomyReplicas.Merge(
            _autonomy.Record,
            _autonomy.Record with { Level = AutonomyLevel.Assisted, LevelSetAt = loweredAt, UpdatedAt = loweredAt, By = "Laptop" },
            _time.GetUtcNow())!;

        Assert.Equal(AutonomyLevel.Assisted, _autonomy.Record.Level);
        Assert.True((await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation))["pending"]!.GetValue<bool>());
        Assert.Equal(0, _reviewer.Asked);

        var darkAt = loweredAt.AddMinutes(5);
        _autonomy.Record = AutonomyReplicas.Merge(
            _autonomy.Record,
            _autonomy.Record with { Level = AutonomyLevel.Dark, LevelSetAt = darkAt, UpdatedAt = darkAt, By = "Laptop" },
            _time.GetUtcNow())!;
        await _sequencing.StartAsync(Worktree, "run-2", Repository, Alias, Alias, null, Cancellation);

        Assert.Equal(AutonomyLevel.Dark, _autonomy.Record.OtherDeviceLevel);
        Assert.Equal("assisted", _runs.Find("run-2")!.Level);
    }

    [Fact]
    public async Task Decide_gate_records_the_chat_answer_by_session_and_the_first_answer_wins()
    {
        await WalkToValidationAsync();

        var first = await _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", "Ship it.", Cancellation);
        var second = await _sequencing.DecideGateAsync("run-1", "personal-validation", "decline", null, Cancellation);

        Assert.Equal("approve", first["decision"]!.GetValue<string>());
        Assert.Equal("session", first["by"]!.GetValue<string>());
        Assert.Equal("approve", second["decision"]!.GetValue<string>());
        Assert.Equal([("approved", "Ship it.")], _records.Recorded);
        Assert.Equal("approve", (await _sequencing.WaitGateAsync("run-1", "personal-validation", Cancellation))["decision"]!.GetValue<string>());
    }

    [Fact]
    public async Task Decide_gate_revise_is_not_recorded_as_an_approval()
    {
        await WalkToValidationAsync();

        await _sequencing.DecideGateAsync("run-1", "personal-validation", "revise", "Rename it.", Cancellation);

        Assert.Empty(_records.Recorded);
    }

    [Fact]
    public async Task Decide_gate_refuses_an_unknown_decision_and_a_gate_the_run_is_not_at()
    {
        await StartAsync();

        Assert.Equal("sequencer.unknown_decision", (await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "personal-validation", "approved", null, Cancellation))).Code);
        Assert.Equal("sequencer.not_at_gate", (await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "personal-validation", "approve", null, Cancellation))).Code);
    }

    [Fact]
    public async Task An_approval_gate_takes_the_persons_answer_on_the_run()
    {
        _configurations.Hold(Alias, SequencerFixtures.EveryField);
        _workspace.Branches = new("main", "main");
        await StartAsync();
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);

        Assert.True((await _sequencing.WaitGateAsync("run-1", "spec-approval", Cancellation))["pending"]!.GetValue<bool>());

        _time.Advance(TimeSpan.FromMinutes(1));
        _records.Record = _records.Record! with { Approval = new RunApproval("approved", "Spec is right.", _time.GetUtcNow(), "approve", null) };

        var answer = await _sequencing.WaitGateAsync("run-1", "spec-approval", Cancellation);
        Assert.Equal("approve", answer["decision"]!.GetValue<string>());
        Assert.Equal("person", answer["by"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_fact_gate_on_a_host_that_reads_no_facts_holds_until_its_timeout_then_parks()
    {
        _configurations.Hold(Alias, SequencerFixtures.EveryField);
        await StartAsync();
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        var answer = await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "defect", Cancellation);
        Assert.Equal("dependencies", answer["gate"]!["id"]!.GetValue<string>());

        Assert.Equal("sequencer.not_a_decision", (await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.DecideGateAsync("run-1", "dependencies", "approve", null, Cancellation))).Code);

        Assert.True((await _sequencing.WaitGateAsync("run-1", "dependencies", Cancellation))["pending"]!.GetValue<bool>());

        _time.Advance(TimeSpan.FromDays(3));
        var waited = await _sequencing.WaitGateAsync("run-1", "dependencies", Cancellation);

        Assert.True(waited["parked"]!.GetValue<bool>());
        var next = await _sequencing.CompleteStepAsync("run-1", "dependencies", "parked", null, null, Cancellation);
        Assert.Equal("implement", next["step"]!.GetValue<string>());
    }
}
