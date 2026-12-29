using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Factory.Shipping;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>
/// Backlog's answer to <c>delivery.sequencer@1</c> (local ADR 0094 §25 and §26): what a run pins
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
    private readonly FakeConfigurationFiles _files = new();
    private readonly FactorySequencing _sequencing;

    public FactorySequencingTests()
    {
        _configurations.Hold(Alias, WithEntry(SequencerFixtures.DefaultLanes), commit: "c3");
        _sequencing = new FactorySequencing(
            _configurations, _autonomy, _runs, _workspace, _records, _entries, _reviewer, _time,
            new SequencerWaitOptions(TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1)),
            pauses: _pauses,
            openPullRequests: _openPullRequests,
            pauseNotices: _pauseNotices,
            files: _files);
    }

    /// <summary><paramref name="configuration"/> committing <paramref name="autonomy"/>.</summary>
    private static string WithAutonomy(string configuration, string autonomy)
    {
        var parsed = JsonNode.Parse(configuration)!.AsObject();
        parsed["autonomy"] = JsonNode.Parse(autonomy);
        return parsed.ToJsonString();
    }

    private const string Sha = "89abcdef0123456789abcdef0123456789abcdef";

    private static string WithEntry(string configuration)
    {
        var parsed = JsonNode.Parse(configuration)!.AsObject();
        parsed["entry"] = new JsonObject { ["onStart"] = "in-progress" };
        return parsed.ToJsonString();
    }

    private string? _heldTo;

    private Task<JsonObject> StartAsync(string runId = "run-1") =>
        _sequencing.StartAsync(Worktree, runId, Repository, Alias, null, FactoryConfigurationFile.Path, "c3", Entry, _heldTo, Cancellation);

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

    // ------------------------------------------------------------------ the limits (§27)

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

    /// <summary>The failures limit is the one the run's pinned file commits; the record's own
    /// limits are no longer read.</summary>
    [Fact]
    public async Task The_failures_limit_is_the_pinned_files()
    {
        _autonomy.Record = AutonomyRecord.Default(Alias) with { Level = AutonomyLevel.Dark, Limits = new AutonomyLimits(PauseAfterFailures: 1) };
        _workspace.StackConfig = DarkCeiling;

        await BlockAsync("run-1");
        Assert.Null(_pauses.Find(Repository));

        _configurations.Hold(Alias, WithAutonomy(WithEntry(SequencerFixtures.DefaultLanes), """{ "limits": { "pauseAfterFailures": 1 } }"""), commit: "c3");
        await BlockAsync("run-2");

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
        _configurations.Hold(Alias, WithAutonomy(WithEntry(SequencerFixtures.DefaultLanes), """{ "limits": { "pauseAfterFailures": 1 } }"""), commit: "c3");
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
    public async Task Get_configuration_answers_the_committed_file_its_path_commit_and_the_persons_level()
    {
        AtLevel(AutonomyLevel.Factory);
        _configurations.Hold(Alias, WithAutonomy(WithEntry(SequencerFixtures.DefaultLanes), """{ "limits": { "mergesPerDay": 2 }, "autoMerge": true }"""), commit: "c3");

        var answer = await _sequencing.GetConfigurationAsync(Alias, null, Cancellation);

        Assert.Equal(".devbook/factory.json", answer["configuration"]!.GetValue<string>());
        Assert.Equal("c3", answer["version"]!.GetValue<string>());
        Assert.Equal(["feature", "bug", "spec"], answer["lanes"]!.AsObject().Select(lane => lane.Key));
        Assert.Equal("in-progress", answer["entry"]!["onStart"]!.GetValue<string>());
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""{ "limits": { "mergesPerDay": 2 }, "autoMerge": true, "level": "factory" }"""),
            answer["autonomy"]));
        Assert.Null(answer["none"]);
    }

    [Fact]
    public async Task Get_configuration_on_a_file_without_autonomy_answers_the_level_alone()
    {
        AtLevel(AutonomyLevel.Dark);

        var answer = await _sequencing.GetConfigurationAsync(Alias, null, Cancellation);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "level": "dark" }"""), answer["autonomy"]));
    }

    /// <summary>A commit names the version: the file as that commit holds it, read from the
    /// clone's object store, not the tip.</summary>
    [Fact]
    public async Task Get_configuration_at_a_commit_answers_the_file_that_commit_holds()
    {
        var older = WithAutonomy(SequencerFixtures.DefaultLanes, """{ "switches": { "spotCheck": "25%" } }""");
        _files.AnswerAt(Alias, Sha, new FactoryFileRead(FactoryConfigurationSource.Clone, older, Sha, null));

        var answer = await _sequencing.GetConfigurationAsync(Alias, Sha, Cancellation);

        Assert.Equal(Sha, answer["version"]!.GetValue<string>());
        Assert.Null(answer["entry"]);
        Assert.Equal("25%", answer["autonomy"]!["switches"]!["spotCheck"]!.GetValue<string>());
        Assert.Equal("assisted", answer["autonomy"]!["level"]!.GetValue<string>());
    }

    /// <summary>The tip Backlog reads answers for its own commit, which the clone may not hold
    /// yet.</summary>
    [Fact]
    public async Task Get_configuration_at_the_tips_commit_answers_the_tip()
    {
        Assert.Equal("c3", (await _sequencing.GetConfigurationAsync(Alias, "c3", Cancellation))["version"]!.GetValue<string>());
    }

    /// <summary>None where the commit holds no file, where no source can read the commit, where
    /// the repository commits none, and where no source answers — as devbook's sequencer reads
    /// them all.</summary>
    [Fact]
    public async Task Get_configuration_answers_none_where_the_commit_holds_no_file_or_cannot_be_read()
    {
        _files.AnswerAt(Alias, Sha, new FactoryFileRead(FactoryConfigurationSource.None, null, Sha, null));

        Assert.True((await _sequencing.GetConfigurationAsync(Alias, Sha, Cancellation))["none"]!.GetValue<bool>());
        Assert.True((await _sequencing.GetConfigurationAsync(Alias, "fedcba98", Cancellation))["none"]!.GetValue<bool>());
        Assert.True((await _sequencing.GetConfigurationAsync("unknown", null, Cancellation))["none"]!.GetValue<bool>());

        _configurations.Reads[Alias] = new FactoryConfigurationRead(Alias, FactoryConfigurationSource.Unreadable, null, null, null, [], null, null, null);
        Assert.True((await _sequencing.GetConfigurationAsync(Alias, null, Cancellation))["none"]!.GetValue<bool>());
        Assert.Equal("sequencer.no_configuration", (await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, FactoryConfigurationFile.Path, null, Entry, null, Cancellation))).Code);
    }

    /// <summary>The level is each person's: a file that commits one is refused as shape, both
    /// when it is read and when a run would pin it — never answered with the person's level
    /// over it.</summary>
    [Fact]
    public async Task A_committed_level_is_refused_as_shape_and_starts_no_run()
    {
        AtLevel(AutonomyLevel.Factory);
        _configurations.Hold(Alias, WithAutonomy(SequencerFixtures.DefaultLanes, """{ "level": "dark" }"""), commit: "c3");

        var read = await Assert.ThrowsAsync<SequencerRefusal>(() => _sequencing.GetConfigurationAsync(Alias, null, Cancellation));
        var start = await Assert.ThrowsAsync<SequencerRefusal>(() => StartAsync());

        Assert.Equal("sequencer.configuration_refused", read.Code);
        Assert.Contains("shape", read.Message, StringComparison.Ordinal);
        Assert.Equal("sequencer.configuration_refused", start.Code);
        Assert.Null(_runs.Find("run-1"));
    }

    [Fact]
    public async Task A_committed_file_the_checker_refuses_is_refused_with_its_codes()
    {
        var refused = JsonNode.Parse(SequencerFixtures.DefaultLanes)!.AsObject();
        refused["start"] = new JsonArray("scope");
        _configurations.Hold(Alias, refused.ToJsonString(), commit: "c3");

        Assert.Contains("shared-start", (await Assert.ThrowsAsync<SequencerRefusal>(() => _sequencing.GetConfigurationAsync(Alias, null, Cancellation))).Message, StringComparison.Ordinal);
        Assert.Equal("sequencer.configuration_refused", (await Assert.ThrowsAsync<SequencerRefusal>(() => StartAsync())).Code);
    }

    /// <summary>A run pins the commit it was given and the text the file holds there: the
    /// worktree's own object store answers first, so a tip that moved on is not what it follows.</summary>
    [Fact]
    public async Task Start_pins_the_commit_and_the_text_the_file_holds_there()
    {
        var pinned = WithEntry(SequencerFixtures.EveryField);
        _workspace.Files[(Sha, FactoryConfigurationFile.Path)] = pinned;

        var answer = await _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, "flow-code", FactoryConfigurationFile.Path, Sha, Entry, null, Cancellation);

        Assert.Equal(".devbook/factory.json", answer["configuration"]!.GetValue<string>());
        Assert.Equal(Sha, answer["version"]!.GetValue<string>());
        var run = _runs.Find("run-1")!;
        Assert.Equal(Sha, run.Version);
        Assert.Equal(".devbook/factory.json", run.ConfigurationPath);
        Assert.Equal(pinned, run.Configuration);
        Assert.Equal("flow-code", run.Flow);

        // A later step answers the same pin, whatever the tip reads now.
        _configurations.Hold(Alias, SequencerFixtures.DefaultLanes, commit: "c9");
        Assert.Equal(Sha, (await _sequencing.NextStepAsync("run-1", Cancellation))["version"]!.GetValue<string>());
    }

    /// <summary>The open pull requests limit a start checks is the one the file commits.</summary>
    [Fact]
    public async Task Start_checks_the_open_pull_requests_limit_the_file_commits()
    {
        AtLevel(AutonomyLevel.Factory);
        _workspace.StackConfig = DarkCeiling;
        _openPullRequests.Count = 1;
        _configurations.Hold(Alias, WithAutonomy(WithEntry(SequencerFixtures.DefaultLanes), """{ "limits": { "openPullRequests": 1 } }"""), commit: "c3");

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() => StartAsync());

        Assert.Equal("sequencer.open_pull_requests", refusal.Code);
        Assert.Contains("at its limit of 1", refusal.Message, StringComparison.Ordinal);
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
    public async Task Start_refuses_a_configuration_other_than_the_files_path_and_a_commit_with_no_file()
    {
        Assert.Equal("sequencer.configuration_mismatch", (await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.StartAsync(Worktree, "run-1", Repository, Alias, null, Alias, "c3", null, null, Cancellation))).Code);
        Assert.Equal("sequencer.no_configuration", (await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.StartAsync(Worktree, "run-2", "JSdotNet/None", "none", null, FactoryConfigurationFile.Path, "c3", null, null, Cancellation))).Code);
        Assert.Equal("sequencer.no_configuration", (await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _sequencing.StartAsync(Worktree, "run-3", Repository, Alias, null, FactoryConfigurationFile.Path, Sha, null, null, Cancellation))).Code);
        Assert.Null(_runs.Find("run-1"));
    }

    // ------------------------------------------------------------------ the pause gate (§27)

    [Fact]
    public async Task While_the_repository_is_paused_next_step_answers_the_pause_gate_and_then_the_step_again()
    {
        await StartAsync();
        _pauses.Pause(new RepositoryPause(Repository, "main", 41, "main turned red.", _time.GetUtcNow()));

        var held = await _sequencing.NextStepAsync("run-1", Cancellation);
        var completed = await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);

        Assert.Equal("pause", held["gate"]!["id"]!.GetValue<string>());
        Assert.Equal("pause", held["gate"]!["kind"]!.GetValue<string>());
        Assert.Equal("target-red", held["gate"]!["cause"]!.GetValue<string>());
        Assert.Equal("c3", held["version"]!.GetValue<string>());
        Assert.Equal("pause", completed["gate"]!["id"]!.GetValue<string>());

        _pauses.Resume(Repository, PauseCause.TargetRed, _time.GetUtcNow());

        Assert.Equal("scope", (await _sequencing.NextStepAsync("run-1", Cancellation))["step"]!.GetValue<string>());
    }

    [Fact]
    public async Task Wait_gate_on_pause_is_pending_while_paused_and_cleared_once_resumed()
    {
        await StartAsync();
        _pauses.Pause(new RepositoryPause(Repository, "main", 0, "Its last 3 runs stopped blocked.", _time.GetUtcNow(), PauseCause.FailuresInARow));

        Assert.True((await _sequencing.WaitGateAsync("run-1", "pause", Cancellation))["pending"]!.GetValue<bool>());

        _pauses.Resume(Repository, PauseCause.FailuresInARow, _time.GetUtcNow());
        var cleared = await _sequencing.WaitGateAsync("run-1", "pause", Cancellation);

        Assert.Equal("pause", cleared["gate"]!.GetValue<string>());
        Assert.True(cleared["cleared"]!.GetValue<bool>());
    }

    /// <summary>Approve on the pause gate is the person's Resume, from chat: it lifts a failures
    /// in a row pause and tells them so; no other decision lifts it.</summary>
    [Fact]
    public async Task Decide_gate_approve_on_pause_resumes_a_failures_pause()
    {
        await StartAsync();
        _pauses.Pause(new RepositoryPause(Repository, "main", 0, "Its last 3 runs stopped blocked.", _time.GetUtcNow(), PauseCause.FailuresInARow));

        var declined = await _sequencing.DecideGateAsync("run-1", "pause", "decline", null, Cancellation);
        Assert.True(declined["held"]!.GetValue<bool>());
        Assert.NotNull(_pauses.Find(Repository));

        var approved = await _sequencing.DecideGateAsync("run-1", "pause", "approve", "Go on.", Cancellation);

        Assert.Equal("approve", approved["decision"]!.GetValue<string>());
        Assert.Equal("session", approved["by"]!.GetValue<string>());
        Assert.Null(_pauses.Find(Repository));
        Assert.Equal(_time.GetUtcNow(), _pauses.LastResumedAt(Repository));
        Assert.Single(_pauseNotices.Resumed);
        Assert.Equal("update-base", (await _sequencing.NextStepAsync("run-1", Cancellation))["step"]!.GetValue<string>());
        Assert.True((await _sequencing.DecideGateAsync("run-1", "pause", "approve", null, Cancellation))["cleared"]!.GetValue<bool>());
    }

    /// <summary>A red target's pause lifts only once the target is green: approve answers held
    /// with the reason, also when it lay beneath the failures pause approve lifted.</summary>
    [Fact]
    public async Task Decide_gate_approve_on_a_red_targets_pause_is_held()
    {
        await StartAsync();
        _pauses.Pause(new RepositoryPause(Repository, "main", 0, "Its last 3 runs stopped blocked.", _time.GetUtcNow(), PauseCause.FailuresInARow));
        _pauses.Pause(new RepositoryPause(Repository, "main", 41, "main turned red.", _time.GetUtcNow()));

        var answer = await _sequencing.DecideGateAsync("run-1", "pause", "approve", null, Cancellation);

        Assert.True(answer["held"]!.GetValue<bool>());
        Assert.Contains("main turned red.", answer["note"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(PauseCause.TargetRed, _pauses.Find(Repository)!.Cause);
        Assert.True((await _sequencing.DecideGateAsync("run-1", "pause", "approve", null, Cancellation))["held"]!.GetValue<bool>());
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
    [InlineData(true, "create", "Plan", "plan")]
    [InlineData(false, "create", "Structure", "structure")]
    [InlineData(false, "defect", "Reproduce", "reproduce")]
    public async Task The_first_phase_answers_the_index_of_the_stage_named_as_the_file_names_it(bool earlier, string kind, string stage, string step)
    {
        _configurations.Hold(Alias, earlier ? FactoryContracts.EarlierLanes : SequencerFixtures.DefaultLanes, commit: "c3");
        _records.Record = _records.Record! with { Stages = ["Update Base", "Scope", stage, "Implement"] };
        await StartAsync();
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);

        var answer = await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, kind, Cancellation);

        Assert.Equal(step, answer["step"]!.GetValue<string>());
        Assert.Equal(2, answer["stageIndex"]?.GetValue<int>());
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
        _configurations.Hold(Alias, SequencerFixtures.EveryField, commit: "c3");
        await StartAsync();
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);

        var answer = await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "feature", Cancellation);

        // The gate with its condition, the step its kind skips with its when; the reason stays
        // on the run for the map.
        Assert.Equal(
            """[{"step":"spec-approval","gate":"approval","condition":{"target":"default-branch"}},{"step":"structure","when":{"kinds":["create"]}}]""",
            answer["skipped"]!.ToJsonString());
        Assert.Equal(2, answer["skippedSoFar"]!.AsArray().Count);
        Assert.Equal("sliced", answer["mode"]!.GetValue<string>());
        Assert.NotNull(answer["together"]);
        // Each step of the pair keeps the sequencer's answer; Backlog's stage indexes sit beside it.
        Assert.Equal("[2,3]", answer["stageIndexes"]!.ToJsonString());
        Assert.Null(answer["together"]![0]!["stageIndex"]);
    }

    // ------------------------------------------------------------------ small changes

    /// <summary>The default lanes, their Personal Validation passed by a change of at most two
    /// files and forty lines in the docs.</summary>
    private static string WithSmallChanges()
    {
        var parsed = JsonNode.Parse(SequencerFixtures.DefaultLanes)!.AsObject();
        foreach (var (_, lane) in parsed["lanes"]!.AsObject())
        {
            lane!["steps"]!["personal-validation"]!["appliesWhen"] = JsonNode.Parse(
                """{ "target": "default-branch", "unlessSmall": { "files": 2, "lines": 40, "paths": ["docs/**"] } }""");
        }

        return parsed.ToJsonString();
    }

    private async Task<string> StepAfterReadyAsync(ChangeSize? size, AutonomyLevel level = AutonomyLevel.Assisted, params string[] guarded)
    {
        _autonomy.Record = AutonomyRecord.Default(Alias) with { Level = level, ProtectedPaths = guarded };
        _configurations.Hold(Alias, WithSmallChanges(), commit: "c3");
        _workspace.Branches = new RunBranches("main", "main");
        _workspace.Size = size;

        await WalkToValidationAsync();

        return _runs.Find("run-1")!.Current;
    }

    [Fact]
    public async Task A_small_change_into_the_default_branch_passes_personal_validation()
    {
        Assert.Equal("create-pr", await StepAfterReadyAsync(new ChangeSize(["docs/a.md"], 12, "abc")));

        var passed = Assert.Single(_runs.Find("run-1")!.Skipped, step => step.Step == "personal-validation").ToAnswer();
        Assert.Equal("""{"files":1,"lines":12,"head":"abc"}""", passed["small"]!.ToJsonString());
        Assert.Equal("personal-validation", passed["gate"]!.GetValue<string>());
        Assert.Empty(_records.Recorded);
    }

    [Fact]
    public async Task A_change_that_is_not_provably_small_holds_personal_validation() =>
        Assert.Equal("personal-validation", await StepAfterReadyAsync(size: null));

    [Fact]
    public async Task A_small_change_to_a_path_its_lane_does_not_list_holds_personal_validation() =>
        Assert.Equal("personal-validation", await StepAfterReadyAsync(new ChangeSize(["src/App.cs"], 1)));

    [Fact]
    public async Task A_small_change_at_manual_holds_personal_validation() =>
        Assert.Equal("personal-validation", await StepAfterReadyAsync(new ChangeSize(["docs/a.md"], 12), AutonomyLevel.Manual));

    /// <summary>A fixer's brief holds its run for the person, at whatever level the repository runs.</summary>
    [Theory]
    [InlineData(AutonomyLevel.Assisted)]
    [InlineData(AutonomyLevel.Dark)]
    public async Task A_small_change_in_a_run_held_at_manual_holds_personal_validation(AutonomyLevel level)
    {
        _heldTo = "manual";
        _workspace.StackConfig = DarkCeiling;

        Assert.Equal("personal-validation", await StepAfterReadyAsync(new ChangeSize(["docs/a.md"], 12), level));
        Assert.Equal("manual", _runs.Find("run-1")!.Level);
    }

    [Fact]
    public async Task A_run_is_never_raised_by_the_level_it_is_held_to()
    {
        _heldTo = "dark";
        _workspace.StackConfig = DarkCeiling;

        Assert.Equal("assisted", (await StartAsync())["level"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_run_that_reattaches_held_at_manual_falls_to_it_and_stays_there()
    {
        await StartAsync();
        _heldTo = "manual";
        await StartAsync();
        _heldTo = null;

        Assert.Equal("manual", (await StartAsync())["level"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_run_held_to_no_known_level_is_refused()
    {
        _heldTo = "Manual-ish";

        Assert.Equal("sequencer.unknown_level", (await Assert.ThrowsAsync<SequencerRefusal>(() => StartAsync())).Code);
    }

    [Fact]
    public async Task A_small_change_to_a_path_the_repository_protects_holds_personal_validation() =>
        Assert.Equal("personal-validation", await StepAfterReadyAsync(new ChangeSize(["docs/a.md"], 12), AutonomyLevel.Assisted, "docs/**"));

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
        await _sequencing.StartAsync(Worktree, "run-2", Repository, Alias, null, FactoryConfigurationFile.Path, "c3", null, null, Cancellation);
        AtLevel(AutonomyLevel.Factory);
        Assert.Equal("assisted", _runs.Find("run-2")!.Level);
    }

    /// <summary>A lower level another device set later, merged in by replication, reaches a run
    /// in flight at its next gate as a lower made here does; a higher one pulled in never
    /// reaches a run, in flight or next (local ADR 0094 §22 and §24).</summary>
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
        await _sequencing.StartAsync(Worktree, "run-2", Repository, Alias, null, FactoryConfigurationFile.Path, "c3", null, null, Cancellation);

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
        _configurations.Hold(Alias, SequencerFixtures.EveryField, commit: "c3");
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
        _configurations.Hold(Alias, SequencerFixtures.EveryField, commit: "c3");
        await StartAsync();
        await _sequencing.CompleteStepAsync("run-1", "update-base", "updated", null, null, Cancellation);
        await _sequencing.CompleteStepAsync("run-1", "scope", "scoped", null, "defect", Cancellation);
        var answer = await _sequencing.CompleteStepAsync("run-1", "reproduce", "reproduced", null, null, Cancellation);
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
