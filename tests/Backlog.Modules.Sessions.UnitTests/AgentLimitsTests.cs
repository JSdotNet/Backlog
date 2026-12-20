using Backlog.Modules.Sessions.Abstractions;
using Backlog.Tests;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// Backlog's limits on the orchestrating agents (local ADR 0094 §18–§20): today's spend against
/// the daily budget, an entry's spend against the per-item cap, the three-failure pause per
/// repository with its Resume, and the kill switch — and the order a request is held in.
/// </summary>
public sealed class AgentLimitsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private const string Repo = "JSdotNet/Backlog";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- The budget --------------------------------------------------------------------------

    [Fact]
    public void Today_spend_is_the_uncached_tokens_of_the_runs_started_today_in_utc()
    {
        var runs = new[]
        {
            // 1 000 input + 200 cache writes + 300 output: 1 500; the cache reads are left out.
            Run("today", Noon.AddHours(-11), input: 1_000, cacheWrite: 200, output: 300, cacheRead: 90_000),
            Run("late", Noon.AddHours(11).AddMinutes(59), input: 500),
            Run("yesterday", Noon.AddHours(-12).AddTicks(-1), input: 7_000),
            Run("tomorrow", Noon.AddHours(12), input: 7_000),
            Run("unmeasured", Noon, usage: false),
        };

        Assert.Equal(2_000, AgentLimits.SpentOn(runs, DateOnly.FromDateTime(Noon.UtcDateTime)));
    }

    [Fact]
    public void A_day_no_run_recorded_usage_on_has_no_spend_rather_than_zero()
    {
        Assert.Null(AgentLimits.SpentOn([Run("unmeasured", Noon, usage: false)], DateOnly.FromDateTime(Noon.UtcDateTime)));
    }

    [Fact]
    public void The_budget_is_reached_at_its_figure_and_says_what_is_left_until_then()
    {
        var under = Reading(Settings(budget: 10_000), spentToday: 9_999);
        var at = Reading(Settings(budget: 10_000), spentToday: 10_000);
        var none = Reading(Settings(budget: null), spentToday: 1_000_000);

        Assert.False(under.BudgetReached);
        Assert.Equal(1, under.LeftTodayTokens);
        Assert.True(at.BudgetReached);
        Assert.Equal(0, at.LeftTodayTokens);
        Assert.False(none.BudgetReached);
        Assert.Null(none.LeftTodayTokens);
        Assert.Equal(AgentLimits.BudgetRefusal, at.HoldOf(EntryRequest(Guid.NewGuid())));
        Assert.Null(under.HoldOf(EntryRequest(Guid.NewGuid())));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-5L)]
    public void A_budget_or_cap_must_be_above_zero(long tokens)
    {
        Assert.NotNull(AgentLimits.Refusal(tokens, "The daily budget"));
        Assert.Null(AgentLimits.Refusal(null, "The daily budget"));
        Assert.Null(AgentLimits.Refusal(1, "The daily budget"));
    }

    // --- The per-item cap ----------------------------------------------------------------------

    [Fact]
    public void An_entry_spends_every_run_whose_prompt_names_it_on_any_day()
    {
        var entry = Guid.NewGuid();
        var other = Guid.NewGuid();
        var runs = new[]
        {
            Run("first", Noon.AddDays(-3), input: 4_000, entry: entry),
            Run("second", Noon, input: 2_000, entry: entry),
            Run("someone else's", Noon, input: 9_000, entry: other),
        };

        var spent = AgentLimits.SpentByEntry(runs);

        Assert.Equal(6_000, spent[entry]);
        Assert.Equal(9_000, spent[other]);
    }

    [Fact]
    public void An_entry_at_its_cap_is_held_and_one_under_it_is_not()
    {
        var capped = Guid.NewGuid();
        var under = Guid.NewGuid();
        var reading = Reading(Settings(cap: 5_000), byEntry: new() { [capped] = 5_000, [under] = 4_999 });

        Assert.True(reading.CapReached(capped));
        Assert.False(reading.CapReached(under));
        Assert.Equal(AgentLimits.CapRefusal, reading.HoldOf(EntryRequest(capped)));
        Assert.Null(reading.HoldOf(EntryRequest(under)));
        // A plan request names no one entry, so the cap does not hold it.
        Assert.Null(reading.HoldOf(SessionRequests.ForPlan("herdr-ide", Repo, @"D:\Repos\Backlog", Noon)));
    }

    // --- The failure pause ---------------------------------------------------------------------

    [Fact]
    public void Three_failed_sessions_in_a_row_pause_the_repository()
    {
        var (requests, runs) = Dispatched(DeliveryRunStatuses.Blocked, DeliveryRunStatuses.Blocked, DeliveryRunStatuses.Blocked);

        var paused = Assert.Single(AgentLimits.PausedRepositories(requests, runs, [], Resumed()));

        Assert.Equal(Repo, paused.Repository);
        Assert.Equal(3, paused.FailuresInRow);
        Assert.Equal(requests[2].CreatedAt, paused.Since);
    }

    [Fact]
    public void Two_failures_do_not_pause_and_a_landed_session_resets_the_count()
    {
        var (two, twoRuns) = Dispatched(DeliveryRunStatuses.Blocked, DeliveryRunStatuses.Blocked);
        var (reset, resetRuns) = Dispatched(
            DeliveryRunStatuses.Blocked, DeliveryRunStatuses.Blocked, DeliveryRunStatuses.Parked, DeliveryRunStatuses.Blocked, DeliveryRunStatuses.Blocked);

        Assert.Empty(AgentLimits.PausedRepositories(two, twoRuns, [], Resumed()));
        Assert.Empty(AgentLimits.PausedRepositories(reset, resetRuns, [], Resumed()));
    }

    [Fact]
    public void A_cancelled_or_unfinished_session_counts_neither_way()
    {
        var (requests, runs) = Dispatched(
            DeliveryRunStatuses.Blocked, DeliveryRunStatuses.Cancelled, DeliveryRunStatuses.Blocked, DeliveryRunStatuses.InProgress, DeliveryRunStatuses.Blocked);

        Assert.Equal(3, Assert.Single(AgentLimits.PausedRepositories(requests, runs, [], Resumed())).FailuresInRow);
    }

    [Fact]
    public void A_session_that_ended_without_finishing_its_run_failed_and_a_live_one_has_not_yet()
    {
        var ended = Started("desktop-ended", Noon);
        var live = Started("desktop-live", Noon.AddMinutes(1));
        var sessions = new[]
        {
            StubSessionSource.Claude("transcript-ended", "desktop-ended", state: AgentSessionState.Finished),
            StubSessionSource.Claude("transcript-live", "desktop-live", state: AgentSessionState.Running),
        };
        // The run names the transcript id; the request the desktop id its dispatcher reported.
        var runs = new[] { Run("abandoned", Noon, status: DeliveryRunStatuses.InProgress, sessionId: "transcript-ended") };

        Assert.Equal(DispatchedSessionOutcome.Failed, AgentLimits.OutcomeOf(ended, runs, sessions));
        Assert.Equal(DispatchedSessionOutcome.Undecided, AgentLimits.OutcomeOf(live, runs, sessions));
    }

    [Fact]
    public void A_session_stopped_on_a_usage_limit_neither_fails_nor_resets_the_count()
    {
        var (before, beforeRuns) = Dispatched(DeliveryRunStatuses.Blocked, DeliveryRunStatuses.Blocked);
        var stopped = Started("desktop-stopped", Noon.AddMinutes(2));
        var (after, afterRuns) = Dispatched(3, DeliveryRunStatuses.Blocked);
        // Its run never finished: the session was refused for a usage limit and waits for it to reset.
        DeliveryRun[] runs = [.. beforeRuns, Run("refused", Noon.AddMinutes(2), status: DeliveryRunStatuses.InProgress, sessionId: "transcript-stopped"), .. afterRuns];
        var sessions = new[] { StubSessionSource.Claude("transcript-stopped", "desktop-stopped", state: AgentSessionState.Finished) };
        var activity = new[] { StoppedOnALimit("transcript-stopped", Noon.AddMinutes(2)) };

        var paused = Assert.Single(AgentLimits.PausedRepositories([.. before, stopped, .. after], runs, sessions, Resumed(), activity));

        // Counted as a failure it would make four; as a landing, none.
        Assert.Equal(3, paused.FailuresInRow);
        Assert.Equal(after[0].CreatedAt, paused.Since);
    }

    [Fact]
    public void A_session_whose_last_activity_is_a_limit_refusal_stopped_on_it_and_one_that_ran_on_after_one_failed()
    {
        var stopped = Started("desktop-stopped", Noon);
        var ranOn = Started("desktop-ran-on", Noon.AddMinutes(1));
        var sessions = new[]
        {
            StubSessionSource.Claude("transcript-stopped", "desktop-stopped", state: AgentSessionState.Finished),
            StubSessionSource.Claude("transcript-ran-on", "desktop-ran-on", state: AgentSessionState.Finished),
        };
        var activity = new[]
        {
            StoppedOnALimit("transcript-stopped", Noon.AddMinutes(10)),
            // Refused, resumed once the limit reset, and then ended without finishing its run.
            StoppedOnALimit("transcript-ran-on", Noon.AddMinutes(10)) with
            {
                Runs = [new AgentActivityRun(Noon.AddMinutes(1), Noon.AddMinutes(10)), new AgentActivityRun(Noon.AddHours(5), Noon.AddHours(6))]
            },
        };

        Assert.Equal(DispatchedSessionOutcome.StoppedOnALimit, AgentLimits.OutcomeOf(stopped, [], sessions, activity));
        Assert.Equal(DispatchedSessionOutcome.Failed, AgentLimits.OutcomeOf(ranOn, [], sessions, activity));
    }

    [Fact]
    public void Resume_counts_only_the_sessions_requested_after_it()
    {
        var (requests, runs) = Dispatched(DeliveryRunStatuses.Blocked, DeliveryRunStatuses.Blocked, DeliveryRunStatuses.Blocked);
        var resumedAfterThird = Resumed((Repo.ToUpperInvariant(), requests[2].CreatedAt));
        var (more, moreRuns) = Dispatched(3, DeliveryRunStatuses.Blocked, DeliveryRunStatuses.Blocked);

        Assert.Empty(AgentLimits.PausedRepositories(requests, runs, [], resumedAfterThird));
        Assert.Empty(AgentLimits.PausedRepositories([.. requests, .. more], [.. runs, .. moreRuns], [], resumedAfterThird));

        var (third, thirdRuns) = Dispatched(5, DeliveryRunStatuses.Blocked);

        Assert.Single(AgentLimits.PausedRepositories([.. requests, .. more, .. third], [.. runs, .. moreRuns, .. thirdRuns], [], resumedAfterThird));
    }

    [Fact]
    public void A_paused_repository_holds_its_requests_and_not_another_repositorys()
    {
        var reading = Reading(Settings(), paused: [new PausedRepository(Repo, 3, Noon)]);

        Assert.Contains("paused after 3 failed sessions", reading.HoldOf(EntryRequest(Guid.NewGuid())), StringComparison.Ordinal);
        Assert.Null(reading.HoldOf(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Other", @"D:\Repos\Other", Noon)));
    }

    // --- The kill switch ---------------------------------------------------------------------

    [Fact]
    public void The_kill_switch_holds_every_request_before_any_other_limit()
    {
        var entry = Guid.NewGuid();
        var reading = Reading(
            Settings(budget: 1, cap: 1, killSwitch: true),
            spentToday: 5,
            byEntry: new() { [entry] = 5 },
            paused: [new PausedRepository(Repo, 3, Noon)]);

        Assert.Equal(AgentLimits.KillSwitchRefusal, reading.HoldOf(EntryRequest(entry)));
        Assert.Equal(AgentLimits.KillSwitchRefusal, reading.HoldOf(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Other", @"D:\Other", Noon)));
    }

    // --- The reader --------------------------------------------------------------------------

    [Fact]
    public async Task The_reader_reads_the_settings_every_time_and_keeps_the_runs_a_moment()
    {
        var clock = new FakeTimeProvider(Noon);
        var store = new InMemoryAgentLimitStore(clock);
        var runs = new CountingRuns([Run("today", Noon.AddHours(-1), input: 3_000)]);
        var reader = new AgentLimitsReader(store, runs, new InMemorySessionRequestStore(clock), new StubSessionSource(), clock: clock);

        var first = await reader.ReadAsync(Ct);
        await store.SetKillSwitchAsync(true, Ct);
        var second = await reader.ReadAsync(Ct);

        Assert.Equal(3_000, first.SpentTodayTokens);
        Assert.False(first.Settings.KillSwitch);
        Assert.True(second.Settings.KillSwitch);
        Assert.Equal(1, runs.Reads);

        clock.Advance(AgentLimitsReader.InputsFor);
        await reader.ReadAsync(Ct);

        Assert.Equal(2, runs.Reads);
    }

    [Fact]
    public async Task A_run_source_that_fails_leaves_no_spend_and_no_pause()
    {
        var store = new InMemoryAgentLimitStore();
        await store.SetBudgetAsync(100, null, Ct);
        var reader = new AgentLimitsReader(store, new FailingRuns(), null, null);

        var reading = await reader.ReadAsync(Ct);

        Assert.Null(reading.SpentTodayTokens);
        Assert.False(reading.BudgetReached);
        Assert.Empty(reading.Paused);
    }

    [Fact]
    public async Task The_reader_reads_the_usage_limit_refusals_from_the_session_records()
    {
        var clock = new FakeTimeProvider(Noon.AddHours(1));
        var requests = new InMemorySessionRequestStore(clock);
        var sessions = new List<AgentSession>();
        var records = new List<AgentSessionRecord>();

        for (var i = 0; i < AgentLimits.FailuresToPause; i++)
        {
            requests.Add(Started($"desktop-{i}", Noon.AddMinutes(i)));
            var session = StubSessionSource.Claude($"transcript-{i}", $"desktop-{i}", state: AgentSessionState.Finished);
            sessions.Add(session);
            records.Add(new AgentSessionRecord(session, StoppedOnALimit($"transcript-{i}", Noon.AddMinutes(i + 1)), Noon.AddMinutes(i + 1)));
        }

        var reader = new AgentLimitsReader(
            new InMemoryAgentLimitStore(clock), null, requests, new StubSessionSource(sessions), new HeldRecords(records), clock);

        Assert.Empty((await reader.ReadAsync(Ct)).Paused);
    }

    /// <summary>A linked session was started before the request linked it, so its record may
    /// have been last written before that request was made: its usage-limit stop still reads.</summary>
    [Fact]
    public async Task The_reader_reads_a_linked_sessions_usage_limit_stop_recorded_before_its_request()
    {
        var clock = new FakeTimeProvider(Noon.AddHours(1));
        var requests = new InMemorySessionRequestStore(clock);
        var sessions = new List<AgentSession>();
        var records = new List<AgentSessionRecord>();

        for (var i = 0; i < AgentLimits.FailuresToPause; i++)
        {
            requests.Add(Started($"transcript-{i}", Noon.AddMinutes(i)) with { State = SessionRequestState.Linked });
            var session = StubSessionSource.Claude($"transcript-{i}", null, state: AgentSessionState.Finished);
            sessions.Add(session);
            records.Add(new AgentSessionRecord(session, StoppedOnALimit($"transcript-{i}", Noon.AddHours(-2)), Noon.AddHours(-2)));
        }

        var reader = new AgentLimitsReader(
            new InMemoryAgentLimitStore(clock), null, requests, new StubSessionSource(sessions), new HeldRecords(records), clock);

        Assert.Empty((await reader.ReadAsync(Ct)).Paused);
    }

    /// <summary>Only the sessions of requests dispatched after the person last resumed the
    /// repository count toward its pause, so only their records are read.</summary>
    [Fact]
    public async Task The_reader_reads_the_records_of_only_the_sessions_dispatched_since_the_last_resume()
    {
        var clock = new FakeTimeProvider(Noon.AddHours(-1));
        var store = new InMemoryAgentLimitStore(clock);
        var requests = new InMemorySessionRequestStore(clock);
        requests.Add(Started("before-resume", Noon.AddHours(-3)));
        await store.ResumeRepositoryAsync(Repo, Ct);
        clock.Advance(TimeSpan.FromHours(2));
        requests.Add(Started("after-resume", Noon));
        var held = new HeldRecords([]);
        var reader = new AgentLimitsReader(store, null, requests, new StubSessionSource(), held, clock);

        await reader.ReadAsync(Ct);

        Assert.Equal(["after-resume"], held.AskedFor);
    }

    // --- Helpers -----------------------------------------------------------------------------

    private static AgentLimitSettings Settings(long? budget = null, long? cap = null, bool killSwitch = false) =>
        AgentLimitSettings.None with { DailyBudgetTokens = budget, ItemCapTokens = cap, KillSwitch = killSwitch };

    private static AgentLimitsReading Reading(
        AgentLimitSettings settings,
        long? spentToday = null,
        Dictionary<Guid, long>? byEntry = null,
        IReadOnlyList<PausedRepository>? paused = null) =>
        new(settings, spentToday, byEntry ?? [], paused ?? [], DateOnly.FromDateTime(Noon.UtcDateTime));

    private static Dictionary<string, DateTimeOffset> Resumed(params (string Repository, DateTimeOffset At)[] resumed) =>
        resumed.ToDictionary(pair => pair.Repository, pair => pair.At, StringComparer.OrdinalIgnoreCase);

    private static SessionRequest EntryRequest(Guid entry) => SessionRequests.ForEntry(entry, Repo, @"D:\Repos\Backlog", Noon);

    private static SessionRequest Started(string sessionId, DateTimeOffset createdAt) =>
        EntryRequest(Guid.NewGuid()) with { State = SessionRequestState.Started, SessionId = sessionId, CreatedAt = createdAt };

    /// <summary>One dispatched request per status, a minute apart, each with a run that ended so.</summary>
    private static (SessionRequest[] Requests, DeliveryRun[] Runs) Dispatched(params string[] statuses) => Dispatched(0, statuses);

    private static (SessionRequest[] Requests, DeliveryRun[] Runs) Dispatched(int from, params string[] statuses)
    {
        var requests = new SessionRequest[statuses.Length];
        var runs = new DeliveryRun[statuses.Length];

        for (var i = 0; i < statuses.Length; i++)
        {
            var at = Noon.AddMinutes(from + i);
            var session = $"session-{from + i}";
            requests[i] = Started(session, at);
            runs[i] = Run($"run-{from + i}", at.AddSeconds(30), status: statuses[i], sessionId: session);
        }

        return (requests, runs);
    }

    private static DeliveryRun Run(
        string id,
        DateTimeOffset startedAt,
        long input = 0,
        long cacheWrite = 0,
        long output = 0,
        long cacheRead = 0,
        bool usage = true,
        Guid? entry = null,
        string status = DeliveryRunStatuses.Done,
        string? sessionId = null)
    {
        var tokens = new DeliveryRunTokens(1, input, output, 0, cacheRead, cacheWrite);
        IReadOnlyList<DeliveryRunReference> references = entry is { } entryId
            ? [new DeliveryRunReference(DeliveryRunReferenceKind.Task, "item", null, null, null, EntryId: entryId)]
            : [];

        return new DeliveryRun(
            id, "backlog", "wt", "wt", "machine", "Machine", "flow-code", "A run", status, null, references,
            startedAt, startedAt.AddMinutes(5), [],
            usage ? new DeliveryRunTokenUsage(tokens, new DeliveryRunTokens(0, 0, 0, 0, 0, 0), [], []) : null,
            null, [], [])
        {
            SessionIds = sessionId is null ? [] : [sessionId]
        };
    }

    /// <summary>A session that ran from <paramref name="refusedAt"/> less a minute until it was
    /// refused for the five-hour limit at <paramref name="refusedAt"/>, and did nothing after.</summary>
    private static AgentSessionActivity StoppedOnALimit(string sessionId, DateTimeOffset refusedAt) =>
        new(sessionId, AgentSessionKind.Claude, "env-1", "PC", [new AgentActivityRun(refusedAt.AddMinutes(-1), refusedAt)], [])
        {
            LimitHits = [new AgentLimitHit(refusedAt, AgentLimitKind.FiveHour, "five_hour")]
        };

    // Differs from SessionRecordsTests.MemoryStore: holds what it is given and saves nothing.
    // Skips by write time as the disk store does, and keeps the session ids it was asked for.
    private sealed class HeldRecords(IReadOnlyList<AgentSessionRecord> held) : IAgentSessionRecordStore
    {
        public IReadOnlyList<string>? AskedFor { get; private set; }

        public IReadOnlyList<AgentSessionRecord> All() => held;

        public IReadOnlyList<AgentSessionRecord> AmendedSince(DateTimeOffset from) => [.. held.Where(record => record.RecordedAt >= from)];

        public IReadOnlyList<AgentSessionRecord> OfSessions(IReadOnlyCollection<string> sessionIds)
        {
            AskedFor = [.. sessionIds.Order(StringComparer.Ordinal)];

            return [.. held.Where(record => sessionIds.Contains(record.Session.Id, StringComparer.OrdinalIgnoreCase))];
        }

        public SessionRecordUpdate Save(IReadOnlyList<AgentSessionRecord> readings) => throw new NotSupportedException();
    }

    private sealed class CountingRuns(IReadOnlyList<DeliveryRun> runs) : IDeliveryRunSource
    {
        public int Reads { get; private set; }

        public Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default)
        {
            Reads++;

            return Task.FromResult(new DeliveryRunCatalog(runs, []));
        }
    }

    private sealed class FailingRuns : IDeliveryRunSource
    {
        public Task<DeliveryRunCatalog> GetRunsAsync(CancellationToken cancellationToken = default) =>
            throw new IOException("The run folder is locked.");
    }
}
