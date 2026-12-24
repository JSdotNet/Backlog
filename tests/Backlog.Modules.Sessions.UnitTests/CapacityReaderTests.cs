using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// The app measuring a Capacity Reading from its own stores (local ADR 0094 §13): every
/// figure it can read is passed through, and a store that is missing or fails leaves only
/// its own figure unavailable.
/// </summary>
public sealed class CapacityReaderTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 11, 12, 0, 0, TimeSpan.Zero);

    private const string Manager = "manager-1";

    private static readonly PlanUsageAccount Account = new(@"D:\claude\work", "manager-session");

    private readonly FakeTimeProvider _clock = new(Now);

    private readonly HeldRequests _requests = new(
    [
        Request("local_a", Manager),
        Request("local_b", "manager-2")
    ]);

    private readonly HeldSessions _sessions = new(
    [
        Session("local_a", AgentSessionState.Running),
        Session("local_b", AgentSessionState.Stalled)
    ]);

    private readonly HeldPlanUsage _planUsage = new(new PlanUsage(40, Now.AddDays(2)));

    private readonly HeldLoad _load = new(new MachineLoad(42.5, 7.25));

    private static SessionRequest Request(string sessionId, string claimedBy) =>
        new(Guid.NewGuid(), SessionRequestKind.Entry, Guid.NewGuid(), null, "owner/repo", @"D:\repo", SessionRequestState.Started, claimedBy, null, sessionId, Now.AddHours(-2));

    private static AgentSession Session(string desktopId, AgentSessionState state) =>
        new($"id-{desktopId}", AgentSessionKind.Claude, "env", "This PC", "A session", @"D:\repo", "owner/repo", "main", Now.AddHours(-2), Now, state, null, AgentSessionOrigin.Local)
        {
            DesktopSessionId = desktopId
        };

    private CapacityReader Reader(
        bool requests = true,
        bool planUsage = true,
        bool load = true) =>
        new(
            _sessions,
            requests ? _requests : null,
            planUsage ? _planUsage : null,
            load ? _load : null,
            _clock);

    [Fact]
    public async Task Every_figure_the_stores_answer_is_passed_through()
    {
        var reading = await Reader().ReadAsync(CapacityLimits.Default, account: Account, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, reading.WorkingSessions);
        Assert.Equal(40, reading.PlanUsagePercent!.Value, 6);
        Assert.Equal(42.5, reading.CpuPercent);
        Assert.Equal(7.25, reading.FreeMemoryGb);
        Assert.Equal(CapacityLimits.Default, reading.Limits);
    }

    /// <summary>A herdr agent's dispatcher reports its transcript id, and it counts only while
    /// herdr says it is working: blocked is Waiting, and idle is a turn that is over in a
    /// terminal still open, whatever the live marker's recency reads.</summary>
    [Fact]
    public async Task Dispatched_herdr_agents_count_while_herdr_says_working()
    {
        var requests = new HeldRequests(
        [
            Request("local_a", Manager),
            Request("transcript-working", Manager),
            Request("transcript-idle", Manager),
            Request("transcript-blocked", Manager),
            Request("transcript-asking", Manager)
        ]);

        var sessions = new HeldSessions(
        [
            Session("local_a", AgentSessionState.Running),
            Herded("transcript-working", AgentSessionState.Running, HerdrAgentState.Working),
            Herded("transcript-idle", AgentSessionState.Running, HerdrAgentState.Idle),
            Herded("transcript-blocked", AgentSessionState.Waiting, HerdrAgentState.Waiting),
            Herded("transcript-undispatched", AgentSessionState.Running, HerdrAgentState.Working),
            // Working to herdr while it waits on a Backlog question: Waiting, read in upstream.
            Herded("transcript-asking", AgentSessionState.Waiting, HerdrAgentState.Working)
        ]);

        var reading = await new CapacityReader(sessions, requests, null, null, _clock)
            .ReadAsync(CapacityLimits.Default, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, reading.WorkingSessions);

        static AgentSession Herded(string transcriptId, AgentSessionState state, HerdrAgentState herdr) =>
            new(transcriptId, AgentSessionKind.Claude, "env", "This PC", "A herdr session", @"D:\worktrees\herdr\repo\a", null, "herdr/a", Now.AddHours(-1), Now, state, null, AgentSessionOrigin.Local)
            {
                Herdr = new HerdrAgent("t14", herdr)
            };
    }

    [Fact]
    public async Task Given_a_dispatcher_only_its_sessions_count()
    {
        var reading = await Reader().ReadAsync(CapacityLimits.Default, Manager, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, reading.WorkingSessions);
    }

    [Fact]
    public async Task Without_a_request_store_only_the_working_figure_is_unavailable()
    {
        var reading = await Reader(requests: false).ReadAsync(CapacityLimits.Default, account: Account, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(reading.WorkingSessions);
        Assert.NotNull(reading.PlanUsagePercent);
        Assert.NotNull(reading.CpuPercent);
    }

    [Fact]
    public async Task Without_a_machine_load_cpu_and_memory_are_unavailable()
    {
        var reading = await Reader(load: false).ReadAsync(CapacityLimits.Default, account: Account, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(reading.CpuPercent);
        Assert.Null(reading.FreeMemoryGb);
        Assert.Equal(2, reading.WorkingSessions);
        Assert.NotNull(reading.PlanUsagePercent);
    }

    [Fact]
    public async Task A_failing_request_store_leaves_only_the_working_figure_unavailable()
    {
        _requests.Fails = true;

        var reading = await Reader().ReadAsync(CapacityLimits.Default, account: Account, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(reading.WorkingSessions);
        Assert.NotNull(reading.PlanUsagePercent);
        Assert.NotNull(reading.CpuPercent);
    }

    [Fact]
    public async Task A_failing_session_source_leaves_only_the_working_figure_unavailable()
    {
        _sessions.Fails = true;

        var reading = await Reader().ReadAsync(CapacityLimits.Default, account: Account, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(reading.WorkingSessions);
        Assert.NotNull(reading.PlanUsagePercent);
    }

    [Fact]
    public async Task A_failing_machine_load_leaves_cpu_and_memory_unavailable()
    {
        _load.Fails = true;

        var reading = await Reader().ReadAsync(CapacityLimits.Default, account: Account, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(reading.CpuPercent);
        Assert.Null(reading.FreeMemoryGb);
        Assert.Equal(2, reading.WorkingSessions);
    }

    [Fact]
    public async Task Without_a_plan_usage_reader_only_plan_usage_is_unavailable()
    {
        var reading = await Reader(planUsage: false).ReadAsync(CapacityLimits.Default, account: Account, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(reading.PlanUsagePercent);
        Assert.Equal(2, reading.WorkingSessions);
        Assert.NotNull(reading.FreeMemoryGb);
    }

    [Fact]
    public async Task A_failing_plan_usage_reader_leaves_only_plan_usage_unavailable()
    {
        _planUsage.Fails = true;

        var reading = await Reader().ReadAsync(CapacityLimits.Default, account: Account, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(reading.PlanUsagePercent);
        Assert.Equal(2, reading.WorkingSessions);
    }

    [Fact]
    public async Task Plan_usage_is_read_for_the_account_given_and_for_none_without_one()
    {
        await Reader().ReadAsync(CapacityLimits.Default, account: Account, cancellationToken: TestContext.Current.CancellationToken);
        var without = await Reader().ReadAsync(CapacityLimits.Default, account: null, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal([Account], _planUsage.AskedFor);
        Assert.Null(without.PlanUsagePercent);
    }

    [Fact]
    public async Task A_cancelled_read_throws_rather_than_answering_unavailable()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Reader().ReadAsync(CapacityLimits.Default, account: Account, cancellationToken: cancelled.Token));
    }

    [Fact]
    public async Task A_host_that_registers_no_machine_load_reads_cpu_and_memory_unavailable()
    {
        var services = new ServiceCollection();
        services.AddAgentSessionSource();
        // The relay-applied port stands in for the disk readers, so nothing reads the profile.
        services.AddSingleton<IAgentSessionSource>(_sessions);
        services.AddSingleton<ISessionRequestStore>(_requests);

        await using var provider = services.BuildServiceProvider();

        var reading = await provider.GetRequiredService<ICapacityReader>()
            .ReadAsync(CapacityLimits.Default, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(reading.CpuPercent);
        Assert.Null(reading.FreeMemoryGb);
        Assert.Null(reading.PlanUsagePercent);
        Assert.Equal(2, reading.WorkingSessions);
    }

    // Differs from InMemorySessionRequestStore: answers a fixed list and can be told to fail.
    private sealed class HeldRequests(IReadOnlyList<SessionRequest> held) : ISessionRequestStore
    {
        public bool Fails { get; set; }

        public Task<IReadOnlyList<SessionRequest>> ListAsync(SessionRequestState? state = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            return Fails ? throw new IOException("The request store could not be read.") : Task.FromResult(held);
        }

        public Task<SessionRequest> RequestAsync(SessionRequest candidate, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SessionRequest?> GetAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SessionRequest?> NextAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SessionRequestOutcome> ClaimAsync(Guid id, string dispatcher, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SessionRequestOutcome> ReleaseAsync(Guid id, string dispatcher, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SessionRequestOutcome> ReportStartedAsync(Guid id, string dispatcher, string sessionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> IsPausedAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task SetPausedAsync(bool paused, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SessionRequestOutcome> CancelAsync(Guid id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SessionRequestOutcome> MoveAsync(Guid id, int toIndex, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<SessionRequest>> LinkAsync(Guid entryId, IReadOnlyCollection<string> planTags, string sessionId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    // Differs from StubSessionSource: can be told to fail every reading.
    private sealed class HeldSessions(IReadOnlyList<AgentSession> held) : IAgentSessionSource
    {
        public bool Fails { get; set; }

        public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) =>
            GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken);

        public Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            return Fails
                ? throw new IOException("The sessions could not be read.")
                : Task.FromResult(new AgentSessionCatalog(held, [], held.Count));
        }
    }

    private sealed class HeldPlanUsage(PlanUsage held) : IPlanUsageReader
    {
        public bool Fails { get; set; }

        public List<PlanUsageAccount> AskedFor { get; } = [];

        public Task<PlanUsage?> ReadAsync(PlanUsageAccount account, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AskedFor.Add(account);

            // A broken implementation; the contract says it never throws.
            return Fails ? throw new IOException("The plan usage could not be read.") : Task.FromResult<PlanUsage?>(held);
        }
    }

    private sealed class HeldLoad(MachineLoad load) : IMachineLoad
    {
        public bool Fails { get; set; }

        public Task<MachineLoad> ReadAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // A broken implementation; the contract says it never throws.
            return Fails ? throw new InvalidOperationException("The load could not be read.") : Task.FromResult(load);
        }
    }
}
