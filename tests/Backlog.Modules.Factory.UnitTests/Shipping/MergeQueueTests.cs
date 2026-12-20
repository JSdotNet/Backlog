using System.Text.Json;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Factory.UnitTests.Sequencing;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.UnitTests.Shipping;

/// <summary>
/// The merge queue (local ADR 0094 §27): at Dark it merges a watched pull request that
/// <c>pr-merge-ready</c> scored ready on its cleared, green head — one at a time per target, at
/// most the repository's merges a day — watches the target for two hours, reverts a merge that
/// turns it red and pauses the repository until it is green, and sets the spot-check share aside
/// for the person with Looks right and Revert.
/// </summary>
public sealed class MergeQueueTests
{
    private const string Repository = "JSdotNet/Example";
    private const string Head = "0123456789abcdef0123456789abcdef01234567";
    private const string Pushed = "fedcba9876543210fedcba9876543210fedcba98";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeAutonomy _autonomy = new();
    private readonly InMemoryRunStore _runs = new();
    private readonly InMemoryWatches _watches = new();
    private readonly FakePulls _pulls = new();
    private readonly InMemoryQueue _store = new();
    private readonly FakeActs _acts = new();
    private readonly FakeNotices _notices = new();
    private double _draw = 0.99;

    /// <summary>The configuration file the next run pins: the policy it follows.</summary>
    private string _pinned = SequencerFixtures.DefaultLanes;
    private readonly MergeQueue _queue;

    public MergeQueueTests()
    {
        _autonomy.Record = AutonomyRecord.Default("example") with { Level = AutonomyLevel.Dark };
        _time.SetLocalTimeZone(TimeZoneInfo.Utc);
        _queue = new MergeQueue(_runs, _watches, _autonomy, _pulls, _store, _acts, _notices, _time, () => _draw);
    }

    /// <summary>A run at <paramref name="level"/> into <paramref name="target"/>, its pull request
    /// <paramref name="number"/> open with green checks, cleared on <see cref="Head"/>, and — unless
    /// <paramref name="scored"/> says otherwise — scored ready there.</summary>
    private void Ready(int number = 42, string target = "main", string level = "dark", string? scored = ShipEvents.MergeReady, string head = Head)
    {
        var runId = $"run-{number}";
        var run = new SequencerRun
        {
            RunId = runId,
            Worktree = @"D:\Repos\Example",
            Repository = Repository,
            RepositoryAlias = "example",
            Version = "c1",
            Configuration = _pinned,
            Level = level,
            Ceiling = level,
            TargetBranch = target,
            DefaultBranch = "main",
            StartedAt = _time.GetUtcNow().AddMinutes(number),
        };
        _runs.Save(run);

        var watch = new ShipWatch { RunId = runId, Repository = Repository, PullRequest = number, StartedAt = _time.GetUtcNow(), ClearedHead = Head, Head = head };
        if (scored is not null) watch.Steps.Add(new ShipStep(ShipEvents.Ready, "pr-merge-ready", Head, scored, null, _time.GetUtcNow()));
        _watches.Save(watch);

        _pulls.Pulls[number] = Open(number, head);
    }

    private static ShipPullRequest Open(int number, string head, bool green = true) =>
        new($"https://github.com/{Repository}/pull/{number}", IsOpen: true, IsMerged: false, head, ChecksFailing: !green, ChecksGreen: green, Behind: false, Conflicts: false);

    private QueuedMerge Merge(int number = 42) => _store.List().Single(merge => merge.PullRequest == number);

    [Fact]
    public async Task A_pull_request_pr_merge_ready_scored_ready_merges_and_its_target_is_watched_for_two_hours()
    {
        Ready();

        await _queue.TickAsync(Cancellation);

        Assert.Equal([42], _acts.Merged);
        Assert.Equal("main", Merge().Target);
        Assert.Equal(_time.GetUtcNow() + TimeSpan.FromHours(2), Merge().WatchUntil);
        Assert.False(Merge().WatchEnded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("waiting")]
    [InlineData("answered")]
    public async Task Nothing_merges_that_pr_merge_ready_did_not_score_ready(string? scored)
    {
        Ready(scored: scored);

        await _queue.TickAsync(Cancellation);

        Assert.Empty(_acts.Merged);
    }

    [Fact]
    public async Task A_head_pushed_past_the_cleared_one_does_not_merge()
    {
        Ready(head: Pushed);

        await _queue.TickAsync(Cancellation);

        Assert.Empty(_acts.Merged);
    }

    [Fact]
    public async Task Checks_that_are_not_green_hold_the_merge()
    {
        Ready();
        _pulls.Pulls[42] = Open(42, Head, green: false);

        await _queue.TickAsync(Cancellation);

        Assert.Empty(_acts.Merged);
    }

    [Theory]
    [InlineData("factory", AutonomyLevel.Dark)]
    [InlineData("dark", AutonomyLevel.Factory)]
    public async Task Below_dark_nothing_merges(string pinned, AutonomyLevel level)
    {
        _autonomy.Record = _autonomy.Record with { Level = level };
        Ready(level: pinned);

        await _queue.TickAsync(Cancellation);

        Assert.Empty(_acts.Merged);
    }

    /// <summary>At Factory the queue merges once the person switches auto-merge on, read from the
    /// record at each look; the run's level is still the lower of pinned and current.</summary>
    [Theory]
    [InlineData("factory", AutonomyLevel.Factory, true, true)]
    [InlineData("dark", AutonomyLevel.Factory, true, true)]
    [InlineData("factory", AutonomyLevel.Dark, true, true)]
    [InlineData("factory", AutonomyLevel.Factory, false, false)]
    [InlineData("assisted", AutonomyLevel.Factory, true, false)]
    [InlineData("factory", AutonomyLevel.Assisted, true, false)]
    public async Task At_factory_the_queue_merges_only_with_auto_merge_on(string pinned, AutonomyLevel level, bool autoMerge, bool merges)
    {
        _autonomy.Record = _autonomy.Record with { Level = level };
        _pinned = SequencerFixtures.WithAutonomy(SequencerFixtures.DefaultLanes, autoMerge ? """{ "autoMerge": true }""" : "{}");
        Ready(level: pinned);

        await _queue.TickAsync(Cancellation);

        Assert.Equal(merges ? [42] : [], _acts.Merged);
    }

    /// <summary>Auto-merge is the run's pinned file's: a run pinned on a file that switched it
    /// off is not merged, and the record's own switch is no longer read.</summary>
    [Fact]
    public async Task Auto_merge_is_the_one_the_run_pinned()
    {
        _autonomy.Record = _autonomy.Record with { Level = AutonomyLevel.Factory, AutoMerge = true };
        _pinned = SequencerFixtures.WithAutonomy(SequencerFixtures.DefaultLanes, """{ "autoMerge": true }""");
        Ready(41, target: "a", level: "factory");
        await _queue.TickAsync(Cancellation);

        _pinned = SequencerFixtures.WithAutonomy(SequencerFixtures.DefaultLanes, """{ "autoMerge": false }""");
        Ready(42, target: "b", level: "factory");
        await _queue.TickAsync(Cancellation);

        Assert.Equal([41], _acts.Merged);
    }

    [Fact]
    public async Task At_most_the_repositorys_merges_a_day_and_the_rest_wait_for_tomorrow()
    {
        _autonomy.Record = _autonomy.Record with { Limits = new AutonomyLimits(MergesPerDay: 9) };
        _pinned = SequencerFixtures.WithAutonomy(SequencerFixtures.DefaultLanes, """{ "limits": { "mergesPerDay": 2 } }""");
        Ready(41, target: "a");
        Ready(42, target: "b");
        Ready(43, target: "c");

        await _queue.TickAsync(Cancellation);
        Assert.Equal([41, 42], _acts.Merged);

        _time.Advance(TimeSpan.FromHours(16));
        await _queue.TickAsync(Cancellation);

        Assert.Equal([41, 42, 43], _acts.Merged);
    }

    [Fact]
    public async Task Five_merges_a_day_by_default()
    {
        foreach (var number in Enumerable.Range(41, 6)) Ready(number, target: $"t{number}");

        await _queue.TickAsync(Cancellation);

        Assert.Equal(5, _acts.Merged.Count);
    }

    [Fact]
    public async Task One_merge_at_a_time_per_target_until_its_checks_on_the_target_read_green()
    {
        Ready(41);
        Ready(42);

        await _queue.TickAsync(Cancellation);
        Assert.Equal([41], _acts.Merged);

        _acts.Target = TargetChecks.Pending;
        await _queue.TickAsync(Cancellation);
        Assert.Equal([41], _acts.Merged);

        _acts.Target = TargetChecks.Green;
        await _queue.TickAsync(Cancellation);

        Assert.Equal([41, 42], _acts.Merged);
    }

    [Fact]
    public async Task Nothing_merges_onto_a_target_that_is_not_green()
    {
        Ready();
        _acts.Target = TargetChecks.Red;

        await _queue.TickAsync(Cancellation);

        Assert.Empty(_acts.Merged);
        Assert.Null(_store.Find(Repository));
    }

    [Fact]
    public async Task A_red_target_reverts_only_the_newest_merge_into_it()
    {
        Ready(41);
        await _queue.TickAsync(Cancellation);
        Ready(42);
        _time.Advance(TimeSpan.FromMinutes(3));
        await _queue.TickAsync(Cancellation);
        Assert.Equal([41, 42], _acts.Merged);

        _acts.Target = TargetChecks.Red;
        await _queue.TickAsync(Cancellation);

        Assert.Equal([42], _acts.Reverted);
        Assert.Null(Merge(41).RevertReason);
    }

    [Fact]
    public async Task A_red_target_after_the_person_said_Revert_opens_no_second_revert()
    {
        _draw = 0.05;
        Ready(41);
        await _queue.TickAsync(Cancellation);
        _notices.Answers["handle-41"] = SpotCheckAnswer.Revert;
        await _queue.TickAsync(Cancellation);

        _acts.Target = TargetChecks.Red;
        await _queue.TickAsync(Cancellation);

        Assert.Equal([41], _acts.Reverted);
        Assert.NotNull(_store.Find(Repository));
    }

    [Fact]
    public async Task A_target_that_turns_red_within_two_hours_reverts_the_merge_and_pauses_the_repository()
    {
        Ready(41);
        await _queue.TickAsync(Cancellation);

        _acts.Target = TargetChecks.Red;
        _time.Advance(TimeSpan.FromMinutes(30));
        await _queue.TickAsync(Cancellation);

        Assert.Equal([41], _acts.Reverted);
        Assert.Equal(900, Merge(41).RevertPullRequest);
        Assert.NotNull(_store.Find(Repository));
        var paused = Assert.Single(_notices.Paused);
        Assert.Contains("#900", paused.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_paused_repository_merges_nothing_its_revert_merges_once_green_and_a_green_target_resumes_it()
    {
        Ready(41);
        await _queue.TickAsync(Cancellation);
        _acts.Target = TargetChecks.Red;
        await _queue.TickAsync(Cancellation);

        Ready(42, target: "other");
        _pulls.Pulls[900] = Open(900, Pushed, green: false);
        await _queue.TickAsync(Cancellation);
        Assert.Equal([41], _acts.Merged);

        _pulls.Pulls[900] = Open(900, Pushed);
        await _queue.TickAsync(Cancellation);
        Assert.Equal([41, 900], _acts.Merged);
        Assert.Equal("merged", Merge(41).RevertEnded);

        _acts.Target = TargetChecks.Green;
        await _queue.TickAsync(Cancellation);

        Assert.Null(_store.Find(Repository));
        Assert.Single(_notices.Resumed);
        Assert.Equal([41, 900, 42], _acts.Merged);
    }

    /// <summary>A green target lifts only the pause a red target set, and records no resume the
    /// failures in a row would count from — only the person's Resume does; a pause for failures
    /// in a row is the person's to lift.</summary>
    [Fact]
    public async Task A_green_target_lifts_a_red_targets_pause_but_never_a_failures_pause_and_records_no_resume()
    {
        _store.Pause(new RepositoryPause(Repository, "main", 41, "main turned red.", _time.GetUtcNow()));
        _store.Pause(new RepositoryPause("JSdotNet/Other", "main", 0, "Three runs stopped blocked.", _time.GetUtcNow(), PauseCause.FailuresInARow));
        _time.Advance(TimeSpan.FromMinutes(5));

        await _queue.TickAsync(Cancellation);

        Assert.Null(_store.Find(Repository));
        Assert.Null(_store.LastResumedAt(Repository));
        Assert.NotNull(_store.Find("JSdotNet/Other"));
        Assert.Null(_store.LastResumedAt("JSdotNet/Other"));
        Assert.Equal(Repository, Assert.Single(_notices.Resumed).Repository);
    }

    /// <summary>A target that turns red on a repository already paused for failures in a row
    /// reverts the merge and keeps its pause beneath the failures pause, so a green target never
    /// lifts the failures pause: only the person's Resume does (local ADR 0094 §27).</summary>
    [Fact]
    public async Task A_red_target_never_replaces_a_failures_pause_so_a_green_target_does_not_lift_it()
    {
        Ready(41);
        await _queue.TickAsync(Cancellation);
        _store.Pause(new RepositoryPause(Repository, "main", 0, "Three runs stopped blocked.", _time.GetUtcNow(), PauseCause.FailuresInARow));

        _acts.Target = TargetChecks.Red;
        await _queue.TickAsync(Cancellation);

        Assert.Equal([41], _acts.Reverted);
        Assert.Equal(PauseCause.FailuresInARow, _store.Find(Repository)!.Cause);
        Assert.Equal(PauseCause.FailuresInARow, Assert.Single(_notices.Paused).Held);

        _acts.Target = TargetChecks.Green;
        _time.Advance(TimeSpan.FromMinutes(5));
        await _queue.TickAsync(Cancellation);

        Assert.Equal(PauseCause.FailuresInARow, _store.Find(Repository)!.Cause);
        Assert.Null(_store.LastResumedAt(Repository));
        Assert.Empty(_notices.Resumed);

        // The person's Resume lifts the failures pause; the red target's beneath it then lifts
        // on the next green read.
        Assert.NotNull(_store.Resume(Repository, PauseCause.FailuresInARow, _time.GetUtcNow()));
        Assert.Equal(PauseCause.TargetRed, _store.Find(Repository)!.Cause);
        await _queue.TickAsync(Cancellation);
        Assert.Null(_store.Find(Repository));
        Assert.Equal(PauseCause.TargetRed, Assert.Single(_notices.Resumed).Cause);
    }

    /// <summary>A failures pause set while the queue reads a red target's target is not lifted:
    /// the queue lifts a pause only while it is still a red target's.</summary>
    [Fact]
    public async Task A_failures_pause_set_while_the_target_is_read_is_not_lifted_by_a_green_target()
    {
        _store.Pause(new RepositoryPause(Repository, "main", 41, "main turned red.", _time.GetUtcNow()));
        _acts.OnReadTarget = () => _store.Pause(new RepositoryPause(Repository, "main", 0, "Three runs stopped blocked.", _time.GetUtcNow(), PauseCause.FailuresInARow));

        await _queue.TickAsync(Cancellation);

        Assert.Equal(PauseCause.FailuresInARow, _store.Find(Repository)!.Cause);
        Assert.Null(_store.LastResumedAt(Repository));
        Assert.Empty(_notices.Resumed);
    }

    [Fact]
    public async Task A_repository_paused_for_failures_in_a_row_merges_nothing()
    {
        Ready();
        _store.Pause(new RepositoryPause(Repository, "main", 0, "Three runs stopped blocked.", _time.GetUtcNow(), PauseCause.FailuresInARow));

        await _queue.TickAsync(Cancellation);

        Assert.Empty(_acts.Merged);
    }

    [Fact]
    public async Task Two_hours_after_the_merge_the_target_is_no_longer_watched()
    {
        Ready(41);
        await _queue.TickAsync(Cancellation);

        _time.Advance(TimeSpan.FromHours(2));
        await _queue.TickAsync(Cancellation);
        _acts.Target = TargetChecks.Red;
        await _queue.TickAsync(Cancellation);

        Assert.True(Merge(41).WatchEnded);
        Assert.Empty(_acts.Reverted);
        Assert.Null(_store.Find(Repository));
    }

    [Fact]
    public async Task A_revert_GitHub_refuses_still_pauses_and_tells_the_person_to_revert_by_hand()
    {
        Ready(41);
        await _queue.TickAsync(Cancellation);

        _acts.RevertRefusal = "The revert conflicts.";
        _acts.Target = TargetChecks.Red;
        await _queue.TickAsync(Cancellation);

        Assert.Equal("The revert conflicts.", Merge(41).RevertRefused);
        Assert.NotNull(_store.Find(Repository));
        Assert.Contains("by hand", Assert.Single(_notices.Paused).Reason, StringComparison.Ordinal);
        Assert.False(Merge(41).IsOpen);
    }

    [Fact]
    public async Task A_merge_in_the_spot_check_share_asks_the_person_and_Revert_reverts_it_without_a_pause()
    {
        _draw = 0.05;
        Ready(41);
        await _queue.TickAsync(Cancellation);

        Assert.True(Merge(41).SpotCheck);
        Assert.Equal("handle-41", Merge(41).SpotCheckHandle);

        _notices.Answers["handle-41"] = SpotCheckAnswer.Revert;
        await _queue.TickAsync(Cancellation);

        Assert.Equal(MergeQueue.Revert, Merge(41).SpotCheckAnswer);
        Assert.Equal([41], _acts.Reverted);
        Assert.Null(_store.Find(Repository));
    }

    [Fact]
    public async Task Looks_right_lets_the_merge_stand()
    {
        _draw = 0.05;
        Ready(41);
        await _queue.TickAsync(Cancellation);

        _notices.Answers["handle-41"] = SpotCheckAnswer.LooksRight;
        await _queue.TickAsync(Cancellation);

        Assert.Equal(MergeQueue.LooksRight, Merge(41).SpotCheckAnswer);
        Assert.Empty(_acts.Reverted);
    }

    [Fact]
    public async Task A_merge_outside_the_share_asks_nothing_and_a_zero_share_never_asks()
    {
        _draw = 0.5;
        Ready(41, target: "a");
        await _queue.TickAsync(Cancellation);

        _pinned = SequencerFixtures.WithAutonomy(SequencerFixtures.DefaultLanes, """{ "switches": { "spotCheck": "0%" } }""");
        _draw = 0;
        Ready(42, target: "b");
        await _queue.TickAsync(Cancellation);

        Assert.Equal(2, _store.List().Count);
        Assert.All(_store.List(), merge => Assert.False(merge.SpotCheck));
        Assert.Empty(_notices.Asked);
    }

    [Fact]
    public async Task A_refused_merge_is_tried_again_only_after_the_retry_interval()
    {
        Ready(41);
        _acts.MergeRefusal = "Required review missing.";

        await _queue.TickAsync(Cancellation);
        _time.Advance(TimeSpan.FromMinutes(3));
        await _queue.TickAsync(Cancellation);
        Assert.Equal(1, _acts.Attempts);

        _acts.MergeRefusal = null;
        _time.Advance(MergeQueue.RetryAfter);
        await _queue.TickAsync(Cancellation);

        Assert.Equal(2, _acts.Attempts);
        Assert.Equal([41], _acts.Merged);
    }

    private sealed class InMemoryWatches : IShipWatchStore
    {
        private readonly Dictionary<string, string> _watches = new(StringComparer.Ordinal);

        public ShipWatch? Find(string runId) =>
            _watches.TryGetValue(runId, out var json) ? JsonSerializer.Deserialize<ShipWatch>(json) : null;

        public IReadOnlyList<ShipWatch> List() => [.. _watches.Values.Select(json => JsonSerializer.Deserialize<ShipWatch>(json)!)];

        public void Save(ShipWatch watch) => _watches[watch.RunId] = JsonSerializer.Serialize(watch);
    }

    private sealed class FakePulls : IShipPullRequests
    {
        public Dictionary<int, ShipPullRequest> Pulls { get; } = [];

        public Task<ShipPullRequest?> ReadAsync(string repository, int number, CancellationToken cancellationToken = default) =>
            Task.FromResult(Pulls.GetValueOrDefault(number));

        public Task<DateTimeOffset?> LatestTrustedCommentAsync(string repository, int number, DateTimeOffset after, CancellationToken cancellationToken = default) =>
            Task.FromResult<DateTimeOffset?>(null);
    }

    private sealed class InMemoryQueue : IMergeQueueStore
    {
        private readonly Dictionary<string, string> _merges = new(StringComparer.Ordinal);
        private readonly InMemoryPauses _pauses = new();

        public IReadOnlyList<QueuedMerge> List() => [.. _merges.Values.Select(json => JsonSerializer.Deserialize<QueuedMerge>(json)!)];

        public void Save(QueuedMerge merge) => _merges[merge.RunId] = JsonSerializer.Serialize(merge);

        public RepositoryPause? Find(string repository) => _pauses.Find(repository);

        public IReadOnlyList<RepositoryPause> Pauses() => _pauses.Pauses();

        public void Pause(RepositoryPause pause) => _pauses.Pause(pause);

        public RepositoryPause? Resume(string repository, PauseCause cause, DateTimeOffset at) => _pauses.Resume(repository, cause, at);

        public DateTimeOffset? LastResumedAt(string repository) => _pauses.LastResumedAt(repository);
    }

    /// <summary>GitHub's side: merges recorded, the target's checks set by the test, and each
    /// revert opened as #900.</summary>
    private sealed class FakeActs : IMergeQueueActs
    {
        public List<int> Merged { get; } = [];

        public List<int> Reverted { get; } = [];

        public int Attempts { get; private set; }

        public string? MergeRefusal { get; set; }

        public string? RevertRefusal { get; set; }

        public TargetChecks Target { get; set; } = TargetChecks.Green;

        /// <summary>Runs while the target is read, for a change that lands in between.</summary>
        public Action? OnReadTarget { get; set; }

        public Task<string?> MergeAsync(string repository, int pullRequest, string head, CancellationToken cancellationToken = default)
        {
            Attempts++;
            if (MergeRefusal is null) Merged.Add(pullRequest);
            return Task.FromResult(MergeRefusal);
        }

        public Task<TargetChecks> ReadTargetAsync(string repository, string branch, CancellationToken cancellationToken = default)
        {
            OnReadTarget?.Invoke();
            return Task.FromResult(Target);
        }

        public Task<(int? Number, string? Refusal)> OpenRevertAsync(string repository, int pullRequest, CancellationToken cancellationToken = default)
        {
            if (RevertRefusal is not null) return Task.FromResult<(int?, string?)>((null, RevertRefusal));
            Reverted.Add(pullRequest);
            return Task.FromResult<(int?, string?)>((900, null));
        }
    }

    private sealed class FakeNotices : IMergeQueueNotices
    {
        public List<MergeNotice> Asked { get; } = [];

        public Dictionary<string, SpotCheckAnswer> Answers { get; } = new(StringComparer.Ordinal);

        public List<(MergeNotice Merge, string Reason, PauseCause Held)> Paused { get; } = [];

        public List<RepositoryPause> Resumed { get; } = [];

        public Task<string?> SpotCheckAsync(MergeNotice merge, CancellationToken cancellationToken = default)
        {
            Asked.Add(merge);
            return Task.FromResult<string?>($"handle-{merge.PullRequest}");
        }

        public Task<SpotCheckAnswer?> ReadSpotCheckAsync(string handle, CancellationToken cancellationToken = default) =>
            Task.FromResult<SpotCheckAnswer?>(Answers.TryGetValue(handle, out var answer) ? answer : null);

        public Task CloseSpotCheckAsync(string handle, string reason, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task PausedAsync(MergeNotice merge, string reason, PauseCause held, CancellationToken cancellationToken = default)
        {
            Paused.Add((merge, reason, held));
            return Task.CompletedTask;
        }

        public Task FailuresPausedAsync(RepositoryPause pause, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task ResumedAsync(RepositoryPause pause, CancellationToken cancellationToken = default)
        {
            Resumed.Add(pause);
            return Task.CompletedTask;
        }
    }
}
