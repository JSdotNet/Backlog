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
using Backlog.Modules.Sessions.Contracts;
using Backlog.Tests;

using Microsoft.Extensions.Time.Testing;

using ModelContextProtocol;

namespace Backlog.Modules.Sessions.UnitTests.Mcp;

/// <summary>
/// Backlog's limits over MCP (local ADR 0094 §18–§20): <c>get_agent_limits</c> reads the budget
/// beside today's spend; <c>set_kill_switch</c> and <c>resume_repository</c> are the person's acts
/// and answer the limits read back. A dispatcher reads them in <c>check_in</c> and is refused a
/// claim they hold; its wait leaves out what they hold.
/// </summary>
public sealed class AgentLimitToolsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private const string Repo = "JSdotNet/Backlog";

    private readonly FakeTimeProvider _clock = new(Noon);
    private readonly InMemoryAgentLimitStore _store;
    private readonly InMemorySessionRequestStore _queue;
    private readonly List<DeliveryRun> _runs = [];
    private readonly AgentLimitsReader _reader;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public AgentLimitToolsTests()
    {
        _store = new InMemoryAgentLimitStore(_clock);
        _queue = new InMemorySessionRequestStore(_clock);
        _reader = new AgentLimitsReader(_store, new FakeDeliveryRunSource(new DeliveryRunCatalog(_runs, [])), _queue, new StubSessionSource(), clock: _clock);
    }

    private AgentLimitToolsUnderTest Tools() => new(_store, _reader);

    [Fact]
    public async Task The_limits_read_the_budget_beside_today_spend()
    {
        await _store.SetBudgetAsync(10_000, 4_000, Ct);
        _runs.Add(Run("today", Noon.AddHours(-1), 7_500, DeliveryRunStatuses.Done));

        var limits = await Tools().GetAgentLimits.GetAgentLimitsAsync(Ct);

        Assert.False(limits.KillSwitch);
        Assert.Equal("2026-12-04", limits.Budget.Day);
        Assert.Equal(10_000, limits.Budget.DailyTokens);
        Assert.Equal(7_500, limits.Budget.SpentTodayTokens);
        Assert.Equal(2_500, limits.Budget.LeftTodayTokens);
        Assert.False(limits.Budget.Reached);
        Assert.Equal(4_000, limits.Budget.ItemCapTokens);
        Assert.Empty(limits.PausedRepositories);
    }

    [Fact]
    public async Task The_kill_switch_is_set_and_cleared_and_read_back()
    {
        var on = await Tools().SetKillSwitch.SetKillSwitchAsync(true, cancellationToken: Ct);
        var off = await Tools().SetKillSwitch.SetKillSwitchAsync(false, cancellationToken: Ct);

        Assert.True(on.KillSwitch);
        Assert.Equal(Noon, on.KillSwitchSetAt);
        Assert.False(off.KillSwitch);
        Assert.Null(off.KillSwitchSetAt);
    }

    [Fact]
    public async Task Resume_lifts_a_repository_paused_after_three_failures()
    {
        FailThree();

        Assert.Single((await Tools().GetAgentLimits.GetAgentLimitsAsync(Ct)).PausedRepositories);

        _clock.Advance(TimeSpan.FromMinutes(10));
        var resumed = await Tools().ResumeRepository.ResumeRepositoryAsync(Repo, cancellationToken: Ct);

        Assert.Empty(resumed.PausedRepositories);
    }

    [Fact]
    public async Task Resume_refuses_what_is_not_a_repository()
    {
        await Assert.ThrowsAsync<McpException>(() => Tools().ResumeRepository.ResumeRepositoryAsync("Backlog", cancellationToken: Ct));
    }

    [Fact]
    public async Task A_claim_is_refused_while_the_kill_switch_is_on_and_taken_once_it_is_cleared()
    {
        var request = _queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), Repo, @"D:\Repos\Backlog", Noon));
        var tools = new SessionRequestToolsUnderTest(_queue, _clock, limits: _reader);
        await _store.SetKillSwitchAsync(true, Ct);

        var refused = await tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "orchestrator", cancellationToken: Ct);

        Assert.False(refused.Claimed);
        Assert.Equal(AgentLimits.KillSwitchRefusal, refused.Refusal);
        Assert.Equal("requested", refused.Request.State);

        await _store.SetKillSwitchAsync(false, Ct);

        Assert.True((await tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "orchestrator", cancellationToken: Ct)).Claimed);
    }

    /// <summary>Limits that cannot be read hold every claim: the kill switch is among them, so a
    /// failed read never lets it lapse.</summary>
    [Fact]
    public async Task A_claim_is_refused_while_the_limits_cannot_be_read()
    {
        var request = _queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), Repo, @"D:\Repos\Backlog", Noon));
        var tools = new SessionRequestToolsUnderTest(_queue, _clock, limits: new UnreadableLimits());

        var refused = await tools.ClaimSessionRequest.ClaimSessionRequestAsync(request.Id, "orchestrator", cancellationToken: Ct);

        Assert.False(refused.Claimed);
        Assert.Equal(AgentLimits.UnreadableRefusal, refused.Refusal);
        Assert.Equal("requested", refused.Request.State);
    }

    private sealed class UnreadableLimits : IAgentLimitsReader
    {
        public Task<AgentLimitsReading> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<AgentLimitsReading>(new InvalidOperationException("The database is locked."));

        public Task<AgentLimitSettings> ReadSettingsAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<AgentLimitSettings>(new InvalidOperationException("The database is locked."));
    }

    [Fact]
    public async Task A_claim_in_a_paused_repository_is_refused_and_another_repositorys_is_taken()
    {
        FailThree();
        var held = _queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), Repo, @"D:\Repos\Backlog", Noon.AddMinutes(5)));
        var other = _queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Other", @"D:\Repos\Other", Noon.AddMinutes(6)));
        var tools = new SessionRequestToolsUnderTest(_queue, _clock, limits: _reader);

        var refused = await tools.ClaimSessionRequest.ClaimSessionRequestAsync(held.Id, "orchestrator", cancellationToken: Ct);
        var taken = await tools.ClaimSessionRequest.ClaimSessionRequestAsync(other.Id, "orchestrator", cancellationToken: Ct);

        Assert.False(refused.Claimed);
        Assert.Contains("paused after 3 failed sessions in a row", refused.Refusal, StringComparison.Ordinal);
        Assert.True(taken.Claimed);
    }

    [Fact]
    public async Task A_claim_is_refused_once_the_budget_or_the_entry_cap_is_spent()
    {
        var capped = Guid.NewGuid();
        _runs.Add(Run("earlier", Noon.AddDays(-2), 5_000, DeliveryRunStatuses.Done, entry: capped));
        var cappedRequest = _queue.Add(SessionRequests.ForEntry(capped, Repo, @"D:\Repos\Backlog", Noon));
        var fresh = _queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), Repo, @"D:\Repos\Backlog", Noon));
        var tools = new SessionRequestToolsUnderTest(_queue, _clock, limits: _reader);
        await _store.SetBudgetAsync(1_000, 5_000, Ct);

        Assert.Equal(AgentLimits.CapRefusal, (await tools.ClaimSessionRequest.ClaimSessionRequestAsync(cappedRequest.Id, "orchestrator", cancellationToken: Ct)).Refusal);
        Assert.True((await tools.ClaimSessionRequest.ClaimSessionRequestAsync(fresh.Id, "orchestrator", cancellationToken: Ct)).Claimed);

        _runs.Add(Run("today", Noon.AddHours(-1), 1_000, DeliveryRunStatuses.Done));
        _clock.Advance(AgentLimitsReader.InputsFor);
        var another = _queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), Repo, @"D:\Repos\Backlog", _clock.GetUtcNow()));

        Assert.Equal(AgentLimits.BudgetRefusal, (await tools.ClaimSessionRequest.ClaimSessionRequestAsync(another.Id, "orchestrator", cancellationToken: Ct)).Refusal);
    }

    [Fact]
    public async Task The_list_carries_the_kill_switch_and_the_paused_repositories()
    {
        FailThree();
        await _store.SetKillSwitchAsync(true, Ct);
        var tools = new SessionRequestToolsUnderTest(_queue, _clock, limits: _reader);

        var listed = await tools.ListSessionRequests.ListSessionRequestsAsync(cancellationToken: Ct);

        Assert.True(listed.KillSwitch);
        var paused = Assert.Single(listed.PausedRepositories!);
        Assert.Equal(Repo, paused.Repository);
        Assert.Equal(3, paused.FailuresInRow);
    }

    [Fact]
    public async Task Without_limits_the_list_holds_nothing_back()
    {
        var listed = await new SessionRequestToolsUnderTest(_queue, _clock).ListSessionRequests.ListSessionRequestsAsync(cancellationToken: Ct);

        Assert.False(listed.KillSwitch);
        Assert.Empty(listed.PausedRepositories!);
    }

    [Fact]
    public async Task A_dispatcher_check_in_carries_the_limits_and_the_kill_switch_answers_stop()
    {
        var capped = Guid.NewGuid();
        _runs.Add(Run("earlier", Noon.AddDays(-1), 9_000, DeliveryRunStatuses.Done, entry: capped));
        _queue.Add(SessionRequests.ForEntry(capped, Repo, @"D:\Repos\Backlog", Noon));
        _queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), Repo, @"D:\Repos\Backlog", Noon));
        await _store.SetBudgetAsync(50_000, 9_000, Ct);
        var loops = new LoopToolsUnderTest(new InMemoryLoopRegister(_clock), _clock, _queue, limits: _reader);

        var running = await loops.CheckIn.CheckInAsync("dispatcher", "orchestrator", "listening", 5, cancellationToken: Ct);

        Assert.Null(running.Command);
        Assert.NotNull(running.Limits);
        Assert.False(running.Limits.KillSwitch);
        Assert.Equal(50_000, running.Limits.Budget.DailyTokens);
        Assert.Equal([capped], running.Limits.EntriesAtCap);
        // The capped entry's request is held, so one request waits, not two.
        Assert.Equal(1, running.Waiting!.SessionRequests);

        await _store.SetKillSwitchAsync(true, Ct);
        var stopped = await loops.CheckIn.CheckInAsync("dispatcher", "orchestrator", "listening", 5, cancellationToken: Ct);

        Assert.Equal("stop", stopped.Command);
        Assert.Equal(Noon, stopped.CommandSetAt);
        Assert.True(stopped.Limits!.KillSwitch);
        Assert.Equal(0, stopped.Waiting!.SessionRequests);
    }

    [Fact]
    public async Task The_brain_tender_is_not_stopped_by_the_kill_switch()
    {
        await _store.SetKillSwitchAsync(true, Ct);
        var loops = new LoopToolsUnderTest(new InMemoryLoopRegister(_clock), _clock, _queue, limits: _reader);

        var answer = await loops.CheckIn.CheckInAsync("brain-tender", "tender", "listening", 30, cancellationToken: Ct);

        Assert.Null(answer.Command);
        Assert.Null(answer.Limits);
    }

    /// <summary>A project manager checks in with its repository (local ADR 0094 §16): its answer
    /// carries the kill switch, the budget and its own repository's pause alone — no queue,
    /// capacity or entries at cap, since it starts nothing — and the kill switch answers stop.</summary>
    [Fact]
    public async Task A_project_managers_check_in_carries_the_kill_switch_its_repositorys_pause_and_the_limits()
    {
        FailThree();
        await _store.SetBudgetAsync(50_000, 9_000, Ct);
        var register = new InMemoryLoopRegister(_clock);
        var loops = new LoopToolsUnderTest(register, _clock, _queue, limits: _reader);

        var paused = await loops.CheckIn.CheckInAsync("project-manager", "pm-backlog", "listening", 10, repository: " jsdotnet/backlog ", cancellationToken: Ct);
        var other = await loops.CheckIn.CheckInAsync("project-manager", "pm-fincent", "listening", 10, repository: "JSdotNet/Fincent", cancellationToken: Ct);

        Assert.Equal("project-manager", paused.Kind);
        Assert.Equal("jsdotnet/backlog", paused.Repository);
        Assert.Null(paused.Command);
        Assert.Null(paused.Waiting);
        Assert.Null(paused.Capacity);
        Assert.Equal(50_000, paused.Limits!.Budget.DailyTokens);
        Assert.Equal(Repo, Assert.Single(paused.Limits.PausedRepositories).Repository);
        Assert.Empty(paused.Limits.EntriesAtCap);
        Assert.Empty(other.Limits!.PausedRepositories);

        var stored = await register.GetAsync("pm-backlog", Ct);
        Assert.Equal(LoopKind.ProjectManager, stored!.CheckIn.Kind);
        Assert.Equal("jsdotnet/backlog", stored.CheckIn.Repository);

        await _store.SetKillSwitchAsync(true, Ct);
        var stopped = await loops.CheckIn.CheckInAsync("project-manager", "pm-backlog", "listening", 10, repository: Repo, cancellationToken: Ct);

        Assert.Equal("stop", stopped.Command);
        Assert.Equal(Noon, stopped.CommandSetAt);
        Assert.True(stopped.Limits!.KillSwitch);
    }

    /// <summary>Three dispatched sessions in <see cref="Repo"/> whose runs ended blocked.</summary>
    private void FailThree()
    {
        for (var i = 0; i < 3; i++)
        {
            var session = $"failed-{i}";
            _queue.Add(SessionRequests.ForEntry(Guid.NewGuid(), Repo, @"D:\Repos\Backlog", Noon.AddMinutes(-30 + i)) with
            {
                State = SessionRequestState.Started,
                SessionId = session
            });
            _runs.Add(Run($"run-{i}", Noon.AddMinutes(-29 + i), 100, DeliveryRunStatuses.Blocked, sessionId: session));
        }
    }

    private static DeliveryRun Run(string id, DateTimeOffset startedAt, long input, string status, Guid? entry = null, string? sessionId = null) =>
        new(
            id, "backlog", "wt", "wt", "machine", "Machine", "flow-code", "A run", status, null,
            entry is { } entryId ? [new DeliveryRunReference(DeliveryRunReferenceKind.Task, "item", null, null, null, EntryId: entryId)] : [],
            startedAt, startedAt.AddMinutes(5), [],
            new DeliveryRunTokenUsage(new DeliveryRunTokens(1, input, 0, 0, 0, 0), new DeliveryRunTokens(0, 0, 0, 0, 0, 0), [], []),
            null, [], [])
        {
            SessionIds = sessionId is null ? [] : [sessionId]
        };
}
