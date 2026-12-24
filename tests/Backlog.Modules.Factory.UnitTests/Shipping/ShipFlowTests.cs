using System.Text.Json;
using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Factory.UnitTests.Sequencing;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests.Shipping;

/// <summary>
/// The ship flow (local ADR 0094 §2): a run at Dark that opened its pull request ready for review
/// is watched for at most seven days; failing checks, a branch behind or in conflict, and a
/// trusted review comment each queue one ship request naming the block, the pull request and the
/// head; three rounds per event and seven days in all, then the flow stops and a notice asks the
/// person; a push goes through the reviewer and every merge check again.
/// </summary>
public sealed class ShipFlowTests
{
    private const string Repository = "JSdotNet/Example";
    private const string Head = "0123456789abcdef0123456789abcdef01234567";
    private const string Pushed = "fedcba9876543210fedcba9876543210fedcba98";
    private const string PullUrl = "https://github.com/JSdotNet/Example/pull/42";

    private static readonly Guid Entry = Guid.Parse("e500411f-1974-4b38-9490-5746c419d26d");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeAutonomy _autonomy = new();
    private readonly InMemoryRunStore _runs = new();
    private readonly InMemoryShipWatches _watches = new();
    private readonly FakeWorkspace _workspace = new();
    private readonly FakeRunRecords _records = new();
    private readonly FakeReviewer _reviewer = new();
    private readonly FakeShipPullRequests _pulls = new();
    private readonly FakeShipQueue _queue = new();
    private readonly FakeShipNotices _notices = new();
    private readonly ShipFlow _flow;

    /// <summary>Whether the file the next run pins switches auto-merge on.</summary>
    private bool _autoMerge;

    public ShipFlowTests()
    {
        _autonomy.Record = AutonomyRecord.Default("example") with { Level = AutonomyLevel.Dark };
        _records.Record = _records.Record! with { LinkUrls = ["file:///D:/qa/shot.png", PullUrl] };
        _pulls.Pull = Open(Head);
        _flow = new ShipFlow(_runs, _watches, _autonomy, _records, _workspace, _reviewer, _pulls, _queue, _notices, _time);
    }

    private static ShipPullRequest Open(string head, bool failing = false, bool green = false, bool behind = false, bool conflicts = false) =>
        new(PullUrl, IsOpen: true, IsMerged: false, head, failing, green, behind, conflicts);

    /// <summary>A run past Create Pull Request, every merge check of its own passed.</summary>
    private void RunAt(string level = "dark", bool opened = true, string? ship = null)
    {
        var configuration = JsonNode.Parse(SequencerFixtures.DefaultLanes)!.AsObject();
        if (ship is not null) configuration["ship"] = JsonNode.Parse(ship);
        if (_autoMerge) configuration["autonomy"] = new JsonObject { ["autoMerge"] = true };

        var run = SequencerFixtures.Run(configuration.ToJsonString(), level: level);
        var pinned = new SequencerRun
        {
            RunId = run.RunId,
            Worktree = run.Worktree,
            Repository = run.Repository,
            RepositoryAlias = run.RepositoryAlias,
            EntryId = Entry,
            Version = run.Version,
            Configuration = run.Configuration,
            Level = level,
            Ceiling = level,
            TargetBranch = run.TargetBranch,
            DefaultBranch = run.DefaultBranch,
            Kind = "feature",
            Lane = "feature",
            Current = "report-back",
        };

        foreach (var (phase, outcome) in new[]
        {
            ("phase-review", "clean"), ("phase-build-test", "green"), ("phase-verify", "passed"),
            ("phase-spec-check", "aligned"), ("ready", "ready"),
        })
        {
            pinned.PhaseOutcomes[phase] = outcome;
        }

        if (opened) pinned.PhaseOutcomes["phase-create-pr"] = "opened";
        _runs.Save(pinned);
    }

    private ShipWatch Watch => _watches.Find("run-1")!;

    [Fact]
    public async Task A_run_below_dark_is_never_watched()
    {
        RunAt(level: "factory");
        _pulls.Pull = Open(Head, failing: true);

        await _flow.TickAsync(Cancellation);

        Assert.Null(_watches.Find("run-1"));
        Assert.Empty(_queue.Queued);
    }

    [Fact]
    public async Task A_run_that_has_not_opened_its_pull_request_is_not_watched_yet()
    {
        RunAt(opened: false);

        await _flow.TickAsync(Cancellation);

        Assert.Null(_watches.Find("run-1"));
    }

    [Fact]
    public async Task Failing_checks_queue_one_fix_pr_checks_request_naming_the_pull_request_and_head()
    {
        RunAt();
        _pulls.Pull = Open(Head, failing: true);

        await _flow.TickAsync(Cancellation);
        await _flow.TickAsync(Cancellation);

        var queued = Assert.Single(_queue.Queued);
        Assert.Equal(new ShipRequest(Repository, Entry, "fix-pr-checks", 42, Head), queued);
        Assert.Equal(1, Watch.Rounds[ShipEvents.Checks]);
        Assert.Equal(Head, Watch.Pending!.Head);
    }

    [Fact]
    public async Task A_branch_behind_or_in_conflict_comes_before_failing_checks()
    {
        RunAt();
        _pulls.Pull = Open(Head, failing: true, behind: true);

        await _flow.TickAsync(Cancellation);

        Assert.Equal("update-pr-branch", Assert.Single(_queue.Queued).Block);
    }

    [Fact]
    public async Task A_trusted_comment_after_the_watch_began_queues_pr_merge_ready()
    {
        RunAt();
        await _flow.TickAsync(Cancellation);
        Assert.Empty(_queue.Queued);

        _pulls.CommentAt = _time.GetUtcNow().AddMinutes(1);
        _time.Advance(TimeSpan.FromMinutes(3));
        await _flow.TickAsync(Cancellation);

        Assert.Equal("pr-merge-ready", Assert.Single(_queue.Queued).Block);
        Assert.Equal(_pulls.CommentAt, Watch.CommentsSeenUntil);
    }

    [Fact]
    public async Task Next_step_answers_the_queued_block_and_its_budget_and_a_stale_head_stops_the_block()
    {
        RunAt();
        _pulls.Pull = Open(Head, failing: true);
        await _flow.TickAsync(Cancellation);

        var step = await _flow.NextStepAsync(Repository, 42, Head[..12], Cancellation);
        var stale = await _flow.NextStepAsync(Repository, 42, Pushed, Cancellation);

        Assert.Equal("fix-pr-checks", step["step"]!.GetValue<string>());
        Assert.Equal(3, step["budgetLeft"]!.GetValue<int>());
        Assert.True(stale["stale"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Complete_step_answers_the_event_and_the_same_failure_on_the_same_head_is_not_queued_again()
    {
        RunAt();
        _pulls.Pull = Open(Head, failing: true);
        await _flow.TickAsync(Cancellation);

        var answer = await _flow.CompleteStepAsync(Repository, 42, Head, "delivery:fix-pr-checks", "pushed", null, Cancellation);
        _time.Advance(TimeSpan.FromHours(1));
        await _flow.TickAsync(Cancellation);

        Assert.True(answer["watching"]!.GetValue<bool>());
        Assert.Null(Watch.Pending);
        Assert.Single(_queue.Queued);
        Assert.Equal("pushed", Assert.Single(Watch.Steps).Outcome);
    }

    [Fact]
    public async Task A_branch_event_answered_on_a_head_is_not_queued_again_on_it()
    {
        RunAt();
        _pulls.Pull = Open(Head, behind: true);
        await _flow.TickAsync(Cancellation);

        await _flow.CompleteStepAsync(Repository, 42, Head, "update-pr-branch", "current", null, Cancellation);
        await _flow.TickAsync(Cancellation);

        Assert.Equal("update-pr-branch", Assert.Single(_queue.Queued).Block);
    }

    [Theory]
    [InlineData("waiting")]
    [InlineData("rerun")]
    public async Task Checks_left_running_or_re_run_settle_before_the_same_failure_queues_again(string outcome)
    {
        RunAt();
        _pulls.Pull = Open(Head, failing: true);
        await _flow.TickAsync(Cancellation);

        await _flow.CompleteStepAsync(Repository, 42, Head, "fix-pr-checks", outcome, null, Cancellation);
        await _flow.TickAsync(Cancellation);
        Assert.Single(_queue.Queued);

        _time.Advance(ShipFlow.ChecksSettleFor + TimeSpan.FromMinutes(1));
        await _flow.TickAsync(Cancellation);

        Assert.Equal(2, _queue.Queued.Count);
        Assert.Equal(2, Watch.Rounds[ShipEvents.Checks]);
    }

    [Fact]
    public async Task A_trusted_comment_written_while_another_block_ran_still_queues_pr_merge_ready()
    {
        RunAt();
        _pulls.Pull = Open(Head, failing: true);
        await _flow.TickAsync(Cancellation);

        _pulls.CommentAt = _time.GetUtcNow().AddMinutes(1);
        _time.Advance(TimeSpan.FromMinutes(5));
        await _flow.CompleteStepAsync(Repository, 42, Head, "fix-pr-checks", "pushed", null, Cancellation);
        _pulls.Pull = Open(Pushed);
        await _flow.TickAsync(Cancellation);

        Assert.Equal("pr-merge-ready", _queue.Queued[^1].Block);
    }

    [Fact]
    public async Task A_run_whose_look_fails_leaves_the_other_runs_watched()
    {
        RunAt();
        var broken = new SequencerRun
        {
            RunId = "run-0",
            Worktree = @"D:\Repos\Broken",
            Repository = Repository,
            RepositoryAlias = "example",
            Version = "c1",
            Configuration = "{ not json",
            Level = "dark",
            Ceiling = "dark",
        };
        broken.PhaseOutcomes["phase-create-pr"] = "opened";
        _runs.Save(broken);
        _pulls.Pull = Open(Head, failing: true);
        string? failed = null;
        _flow.Failed += (runId, _) => failed = runId;

        await _flow.TickAsync(Cancellation);

        Assert.Single(_queue.Queued);
        Assert.Equal("run-0", failed);
    }

    [Fact]
    public async Task Complete_step_refuses_an_outcome_the_block_does_not_report()
    {
        RunAt();
        _pulls.Pull = Open(Head, failing: true);
        await _flow.TickAsync(Cancellation);

        var refusal = await Assert.ThrowsAsync<SequencerRefusal>(() =>
            _flow.CompleteStepAsync(Repository, 42, Head, "fix-pr-checks", "merge-ready", null, Cancellation));

        Assert.Equal("sequencer.unknown_outcome", refusal.Code);
    }

    [Fact]
    public async Task The_fourth_failure_on_checks_stops_the_flow_and_asks_the_person()
    {
        RunAt();
        var heads = new[] { "1111111111", "2222222222", "3333333333", "4444444444" };

        foreach (var head in heads)
        {
            _pulls.Pull = Open(head, failing: true);
            await _flow.TickAsync(Cancellation);
            if (Watch.Pending is not null) await _flow.CompleteStepAsync(Repository, 42, head, "fix-pr-checks", "pushed", null, Cancellation);
        }

        Assert.Equal(3, _queue.Queued.Count);
        Assert.False(Watch.IsWatching);
        Assert.Contains("3 rounds on failing checks", Watch.Stopped, StringComparison.Ordinal);
        Assert.Equal(Watch.Stopped, Assert.Single(_notices.Stops).Reason);
    }

    [Fact]
    public async Task The_configurations_ship_budget_replaces_the_default()
    {
        RunAt(ship: """{ "checks": { "budget": 1 } }""");

        _pulls.Pull = Open("1111111111", failing: true);
        await _flow.TickAsync(Cancellation);
        await _flow.CompleteStepAsync(Repository, 42, "1111111111", "fix-pr-checks", "pushed", null, Cancellation);
        _pulls.Pull = Open("2222222222", failing: true);
        await _flow.TickAsync(Cancellation);

        Assert.Single(_queue.Queued);
        Assert.False(Watch.IsWatching);
    }

    [Fact]
    public async Task Seven_days_after_the_watch_began_the_flow_stops_and_asks_the_person()
    {
        RunAt();
        await _flow.TickAsync(Cancellation);

        _time.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));
        _pulls.Pull = Open(Head, failing: true);
        await _flow.TickAsync(Cancellation);

        Assert.Empty(_queue.Queued);
        Assert.Contains("7 days", Watch.Stopped, StringComparison.Ordinal);
        Assert.Single(_notices.Stops);
    }

    [Fact]
    public async Task A_block_that_spent_its_rounds_or_needs_a_person_stops_the_flow()
    {
        RunAt();
        _pulls.Pull = Open(Head, conflicts: true);
        await _flow.TickAsync(Cancellation);

        await _flow.CompleteStepAsync(Repository, 42, Head, "update-pr-branch", "needs-person", "A design conflict.", Cancellation);
        await _flow.TickAsync(Cancellation);

        Assert.False(Watch.IsWatching);
        Assert.Single(_queue.Queued);
        Assert.Single(_notices.Stops);
    }

    [Fact]
    public async Task A_push_goes_through_the_reviewer_and_every_merge_check_again_before_it_is_cleared()
    {
        RunAt();
        await _flow.TickAsync(Cancellation);
        Assert.Equal(Head, Watch.ClearedHead);

        _reviewer.Answer = new StandInReview(true, "other", "model", null, ChecksGreen: true);
        _pulls.Pull = Open(Pushed, green: true);
        await _flow.TickAsync(Cancellation);

        Assert.Equal(1, _reviewer.Asked);
        Assert.Equal(Pushed, Watch.ClearedHead);
        Assert.True(Watch.IsWatching);
    }

    [Fact]
    public async Task A_push_that_now_touches_a_protected_area_comes_to_the_person()
    {
        RunAt();
        await _flow.TickAsync(Cancellation);

        _workspace.Changed = [".github/workflows/ci.yml"];
        _pulls.Pull = Open(Pushed, green: true);
        await _flow.TickAsync(Cancellation);

        Assert.Equal(0, _reviewer.Asked);
        Assert.Equal(Head, Watch.ClearedHead);
        Assert.Contains("protected path", Watch.Stopped, StringComparison.Ordinal);
        Assert.Single(_notices.Stops);
    }

    [Fact]
    public async Task A_run_no_session_request_started_gets_no_ship_session_and_the_person_is_asked()
    {
        RunAt();
        _queue.Refusal = "No session request started the run.";
        _pulls.Pull = Open(Head, failing: true);

        await _flow.TickAsync(Cancellation);

        Assert.Equal("No session request started the run.", Watch.Stopped);
        Assert.Single(_notices.Stops);
    }

    [Fact]
    public async Task A_merged_pull_request_ends_the_watch_without_a_notice()
    {
        RunAt();
        await _flow.TickAsync(Cancellation);

        _pulls.Pull = new ShipPullRequest(PullUrl, IsOpen: false, IsMerged: true, Head, false, true, false, false);
        await _flow.TickAsync(Cancellation);

        Assert.Equal("merged", Watch.Ended);
        Assert.Empty(_notices.Stops);
    }

    [Fact]
    public async Task Lowering_the_repository_below_dark_stops_a_running_watch_without_a_notice()
    {
        RunAt();
        await _flow.TickAsync(Cancellation);

        _autonomy.Record = _autonomy.Record with { Level = AutonomyLevel.Factory };
        _pulls.Pull = Open(Head, failing: true);
        await _flow.TickAsync(Cancellation);

        Assert.False(Watch.IsWatching);
        Assert.Empty(_queue.Queued);
        Assert.Empty(_notices.Stops);
    }

    /// <summary>At Factory with auto-merge on the watch runs so the queue has a cleared head and
    /// its score: it queues <c>pr-merge-ready</c> on a cleared head with green checks.</summary>
    [Fact]
    public async Task At_factory_with_auto_merge_on_a_cleared_green_head_is_scored_for_the_queue()
    {
        _autonomy.Record = _autonomy.Record with { Level = AutonomyLevel.Factory };
        _autoMerge = true;
        RunAt(level: "factory");
        _pulls.Pull = Open(Head, green: true);

        await _flow.TickAsync(Cancellation);

        Assert.Equal(new ShipRequest(Repository, Entry, "pr-merge-ready", 42, Head), Assert.Single(_queue.Queued));
        Assert.Equal(Head, Watch.ClearedHead);
        Assert.True(Watch.IsWatching);
    }

    [Fact]
    public async Task At_factory_without_auto_merge_a_run_is_not_watched()
    {
        _autonomy.Record = _autonomy.Record with { Level = AutonomyLevel.Factory, AutoMerge = true };
        RunAt(level: "factory");
        _pulls.Pull = Open(Head, green: true);

        await _flow.TickAsync(Cancellation);

        Assert.Null(_watches.Find("run-1"));
        Assert.Empty(_queue.Queued);
    }

    /// <summary>At Factory the ship flow fixes nothing — that is Dark's: a failing check, a
    /// branch behind or in conflict, or a trusted comment stops the watch and asks the
    /// person, queuing no session.</summary>
    [Theory]
    [InlineData("checks")]
    [InlineData("branch")]
    [InlineData("comments")]
    public async Task At_factory_with_auto_merge_an_event_stops_the_watch_and_asks_the_person(string @event)
    {
        _autonomy.Record = _autonomy.Record with { Level = AutonomyLevel.Factory };
        _autoMerge = true;
        RunAt(level: "factory");
        await _flow.TickAsync(Cancellation);

        _pulls.Pull = Open(Head, failing: @event == "checks", conflicts: @event == "branch");
        if (@event == "comments") _pulls.CommentAt = _time.GetUtcNow().AddMinutes(1);
        _time.Advance(TimeSpan.FromMinutes(3));
        await _flow.TickAsync(Cancellation);

        Assert.Empty(_queue.Queued);
        Assert.False(Watch.IsWatching);
        Assert.Contains("At Factory the ship flow fixes nothing", Watch.Stopped, StringComparison.Ordinal);
        Assert.Equal(Watch.Stopped, Assert.Single(_notices.Stops).Reason);
    }

    [Fact]
    public async Task At_factory_with_auto_merge_a_push_stops_the_watch_and_asks_no_reviewer()
    {
        _autonomy.Record = _autonomy.Record with { Level = AutonomyLevel.Factory };
        _autoMerge = true;
        RunAt(level: "factory");
        await _flow.TickAsync(Cancellation);

        _reviewer.Answer = new StandInReview(true, "other", "model", null, ChecksGreen: true);
        _pulls.Pull = Open(Pushed, green: true);
        await _flow.TickAsync(Cancellation);

        Assert.Equal(0, _reviewer.Asked);
        Assert.Equal(Head, Watch.ClearedHead);
        Assert.Empty(_queue.Queued);
        Assert.False(Watch.IsWatching);
        Assert.Single(_notices.Stops);
    }

    /// <summary>Auto-merge is the run's pinned file's, so the record's switch turned off since
    /// leaves a running watch alone; the level is read live, and lowering it stops the watch
    /// without a notice — the person set it.</summary>
    [Fact]
    public async Task Auto_merge_is_the_pinned_files_and_lowering_the_level_stops_a_running_watch_without_a_notice()
    {
        _autonomy.Record = _autonomy.Record with { Level = AutonomyLevel.Factory };
        _autoMerge = true;
        RunAt(level: "factory");
        await _flow.TickAsync(Cancellation);
        Assert.True(Watch.IsWatching);

        _autonomy.Record = _autonomy.Record with { AutoMerge = false };
        await _flow.TickAsync(Cancellation);
        Assert.True(Watch.IsWatching);

        _autonomy.Record = _autonomy.Record with { Level = AutonomyLevel.Assisted };
        _pulls.Pull = Open(Head, failing: true);
        await _flow.TickAsync(Cancellation);

        Assert.False(Watch.IsWatching);
        Assert.Empty(_notices.Stops);
    }

    [Fact]
    public void The_limits_default_to_three_rounds_and_seven_days_and_never_watch_longer()
    {
        var limits = ShipLimits.From(JsonNode.Parse("""{ "comments": { "budget": 5 }, "watchDays": 30 }""")!.AsObject());

        Assert.Equal(3, ShipLimits.Default.Budget(ShipEvents.Checks));
        Assert.Equal(5, limits.Budget(ShipEvents.Comments));
        Assert.Equal(3, limits.Budget(ShipEvents.Branch));
        Assert.Equal(7, limits.WatchDays);
    }

    [Fact]
    public async Task A_cleared_head_with_green_checks_queues_pr_merge_ready_once_to_score_it()
    {
        RunAt();
        _pulls.Pull = Open(Head, green: true);

        await _flow.TickAsync(Cancellation);
        await _flow.CompleteStepAsync(Repository, 42, Head, "delivery:pr-merge-ready", ShipEvents.MergeReady, null, Cancellation);
        await _flow.TickAsync(Cancellation);

        var queued = Assert.Single(_queue.Queued);
        Assert.Equal(new ShipRequest(Repository, Entry, "pr-merge-ready", 42, Head), queued);
        Assert.Equal(1, Watch.Rounds[ShipEvents.Ready]);
        Assert.True(Watch.MergeReadyOn(Head[..12]));
        Assert.False(Watch.MergeReadyOn(Pushed));
    }

    [Fact]
    public async Task A_score_that_is_not_ready_leaves_the_head_unready_for_the_merge_queue()
    {
        RunAt();
        _pulls.Pull = Open(Head, green: true);

        await _flow.TickAsync(Cancellation);
        await _flow.CompleteStepAsync(Repository, 42, Head, "pr-merge-ready", "answered", null, Cancellation);
        await _flow.TickAsync(Cancellation);

        Assert.Single(_queue.Queued);
        Assert.False(Watch.MergeReadyOn(Head));
    }

    [Fact]
    public async Task A_repository_the_merge_queue_paused_gets_no_score_until_it_resumes()
    {
        var pauses = new InMemoryPauses();
        pauses.Pause(new RepositoryPause(Repository, "main", 41, "main turned red.", _time.GetUtcNow()));
        var flow = new ShipFlow(_runs, _watches, _autonomy, _records, _workspace, _reviewer, _pulls, _queue, _notices, _time, pauses);
        RunAt();
        _pulls.Pull = Open(Head, green: true);

        await flow.TickAsync(Cancellation);
        Assert.Empty(_queue.Queued);

        pauses.Resume(Repository, PauseCause.TargetRed, _time.GetUtcNow());
        await flow.TickAsync(Cancellation);

        Assert.Equal("pr-merge-ready", Assert.Single(_queue.Queued).Block);
    }

    private sealed class InMemoryShipWatches : IShipWatchStore
    {
        private readonly Dictionary<string, string> _watches = new(StringComparer.Ordinal);

        public ShipWatch? Find(string runId) =>
            _watches.TryGetValue(runId, out var json) ? JsonSerializer.Deserialize<ShipWatch>(json) : null;

        public IReadOnlyList<ShipWatch> List() => [.. _watches.Values.Select(json => JsonSerializer.Deserialize<ShipWatch>(json)!)];

        public void Save(ShipWatch watch) => _watches[watch.RunId] = JsonSerializer.Serialize(watch);
    }

    private sealed class FakeShipPullRequests : IShipPullRequests
    {
        public ShipPullRequest? Pull { get; set; }

        public DateTimeOffset? CommentAt { get; set; }

        public Task<ShipPullRequest?> ReadAsync(string repository, int number, CancellationToken cancellationToken = default) =>
            Task.FromResult(Pull);

        public Task<DateTimeOffset?> LatestTrustedCommentAsync(string repository, int number, DateTimeOffset after, CancellationToken cancellationToken = default) =>
            Task.FromResult(CommentAt is { } at && at > after ? CommentAt : null);
    }

    private sealed class FakeShipQueue : IShipSessionQueue
    {
        public List<ShipRequest> Queued { get; } = [];

        public string? Refusal { get; set; }

        public Task<string?> QueueAsync(ShipRequest request, CancellationToken cancellationToken = default)
        {
            if (Refusal is null) Queued.Add(request);
            return Task.FromResult(Refusal);
        }
    }

    private sealed class FakeShipNotices : IShipNotices
    {
        public List<ShipStop> Stops { get; } = [];

        public Task StoppedAsync(ShipStop stop, CancellationToken cancellationToken = default)
        {
            Stops.Add(stop);
            return Task.CompletedTask;
        }
    }
}
