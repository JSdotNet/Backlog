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
/// <c>check_in</c> (local ADR 0094 §12): a check-in is recorded per loop session, its answer
/// carries the command the person last set — none by default — and a dispatcher's answer
/// carries the session requests and answer deliveries waiting.
/// </summary>
public class LoopToolsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 11, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Noon);
    private readonly InMemoryLoopRegister _register;
    private readonly InMemorySessionRequestStore _requests;
    private readonly HeldWaitingQuestions _questions = new();
    private readonly LoopToolsUnderTest _tools;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public LoopToolsTests()
    {
        _register = new InMemoryLoopRegister(_clock);
        _requests = new InMemorySessionRequestStore(_clock);
        _tools = new LoopToolsUnderTest(_register, _clock, _requests, _questions);
    }

    [Fact]
    public async Task A_first_check_in_is_recorded_and_carries_no_command()
    {
        var answer = await _tools.CheckIn.CheckInAsync("dispatcher", " manager-session ", "listening", 30, requests: 1, sessions: 2, cancellationToken: Ct);

        Assert.Equal("manager-session", answer.SessionId);
        Assert.Equal("dispatcher", answer.Kind);
        Assert.Null(answer.Command);
        Assert.Null(answer.CommandSetAt);
        Assert.Equal(Noon, answer.CheckedInAt);
        Assert.Equal(Noon + TimeSpan.FromMinutes(40), answer.StalledAfter);

        var stored = await _register.GetAsync("manager-session", Ct);
        Assert.NotNull(stored);
        Assert.Equal(LoopActivity.Listening, stored.CheckIn.Activity);
        Assert.Equal(new LoopHeldWork(1, 0, 2, 0), stored.CheckIn.Held);
    }

    /// <summary>The round trip: the person sets a command through the monitor a screen
    /// uses, and the loop's next check-in carries it until they set another.</summary>
    [Fact]
    public async Task The_command_the_person_sets_reaches_every_next_check_in()
    {
        var monitor = new LoopSessionMonitor(_register, clock: _clock);
        await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);

        _clock.Advance(TimeSpan.FromMinutes(1));
        await monitor.SetCommandAsync("manager-session", LoopCommand.Pause, Ct);
        _clock.Advance(TimeSpan.FromMinutes(1));

        var paused = await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);
        var stillPaused = await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);

        Assert.Equal("pause", paused.Command);
        Assert.Equal(Noon + TimeSpan.FromMinutes(1), paused.CommandSetAt);
        Assert.Equal("pause", stillPaused.Command);

        await monitor.SetCommandAsync("manager-session", LoopCommand.Resume, Ct);
        Assert.Equal("resume", (await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "working", 5, cancellationToken: Ct)).Command);

        await monitor.SetCommandAsync("manager-session", LoopCommand.Stop, Ct);
        Assert.Equal("stop", (await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct)).Command);
    }

    /// <summary>A dispatch wait moves only the time (local ADR 0094 §12); the next
    /// <c>check_in</c> records everything it says again.</summary>
    [Fact]
    public async Task A_check_in_after_a_wait_records_the_full_check_in_again()
    {
        await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "holding", 5, requests: 1, cancellationToken: Ct);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _register.RecordWaitAsync("manager-session", _clock.GetUtcNow(), Ct);
        _clock.Advance(TimeSpan.FromMinutes(1));

        var answer = await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "working", 15, sessions: 2, cancellationToken: Ct);

        Assert.Equal(Noon + TimeSpan.FromMinutes(2), answer.CheckedInAt);

        var stored = await _register.GetAsync("manager-session", Ct);
        Assert.NotNull(stored);
        Assert.Equal(LoopActivity.Working, stored.CheckIn.Activity);
        Assert.Equal(15, stored.CheckIn.HeartbeatMinutes);
        Assert.Equal(new LoopHeldWork(0, 0, 2, 0), stored.CheckIn.Held);
        Assert.Equal(Noon + TimeSpan.FromMinutes(2), stored.CheckIn.At);
        Assert.Null(stored.CheckIn.ReportedAt);
    }

    [Fact]
    public async Task A_command_is_kept_per_loop_session()
    {
        var monitor = new LoopSessionMonitor(_register, clock: _clock);
        await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);
        await _tools.CheckIn.CheckInAsync("brain-tender", "brain-session", "listening", 15, cancellationToken: Ct);

        await monitor.SetCommandAsync("brain-session", LoopCommand.Stop, Ct);

        Assert.Null((await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct)).Command);
        Assert.Equal("stop", (await _tools.CheckIn.CheckInAsync("brain-tender", "brain-session", "working", 15, cancellationToken: Ct)).Command);
    }

    [Fact]
    public async Task A_command_on_a_session_that_never_checked_in_sets_nothing()
    {
        var monitor = new LoopSessionMonitor(_register, clock: _clock);

        Assert.Null(await monitor.SetCommandAsync("nobody", LoopCommand.Pause, Ct));
        Assert.Empty(await _register.ListAsync(Ct));
    }

    [Fact]
    public async Task A_dispatchers_answer_carries_the_requests_and_deliveries_waiting()
    {
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));
        var claimed = _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));
        await _requests.ClaimAsync(claimed.Id, "manager-1", Ct);
        _questions.AddPendingDelivery("asking-session", "Which branch?", "main", Noon);

        var answer = await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);

        Assert.Equal(new LoopWaitingPayload(SessionRequests: 1, Deliveries: 1), answer.Waiting);
    }

    [Fact]
    public async Task A_brain_tenders_answer_carries_no_queue()
    {
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));

        var answer = await _tools.CheckIn.CheckInAsync("brain-tender", "brain-session", "working", 15, notes: 3, cancellationToken: Ct);

        Assert.Equal("brain-tender", answer.Kind);
        Assert.Null(answer.Waiting);
    }

    // --- The sessions requirements, case by case -------------------------------------------

    /// <summary>Three dispatched sessions, each Started by the Manager and reading
    /// <paramref name="state"/> in the session list.</summary>
    private StubSessionSource DispatchedSessions(AgentSessionState state)
    {
        for (var i = 1; i <= 3; i++)
        {
            _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddHours(-1))
                with { State = SessionRequestState.Started, ClaimedBy = "manager-session", SessionId = $"local_{i}" });
        }

        return new StubSessionSource(
            StubSessionSource.Claude("session-1", "local_1", state: state),
            StubSessionSource.Claude("session-2", "local_2", state: state),
            StubSessionSource.Claude("session-3", "local_3", state: state));
    }

    [Fact]
    public async Task Three_sessions_wait_on_questions()
    {
        // Given three dispatched sessions each hold an open question, so the session list reads
        // them Waiting, under a Manager whose limit of three they would fill if they counted
        var sessions = DispatchedSessions(AgentSessionState.Waiting);
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));
        var tools = new LoopToolsUnderTest(_register, _clock, _requests, _questions, new CapacityReader(sessions, _requests, null, null, _clock));

        // When a Manager checks its capacity
        var answer = await tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, maxSessions: 3, cancellationToken: Ct);

        // Then none of the three counts as working
        Assert.Equal(0, answer.Capacity!.WorkingSessions);
        // And it may start the next session request
        Assert.True(answer.Capacity.HasRoom);
        Assert.Equal(1, answer.Waiting!.SessionRequests);
    }

    [Fact]
    public async Task Sessions_waiting_on_questions()
    {
        // Given a Manager with a limit of three sessions
        // And three dispatched sessions all Waiting, on a machine whose load the app measures
        var sessions = DispatchedSessions(AgentSessionState.Waiting);
        var tools = new LoopToolsUnderTest(_register, _clock, _requests, _questions, new CapacityReader(sessions, _requests, null, new HeldLoad(new MachineLoad(42.5, 7.25)), _clock));
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));

        // When it checks in with a request waiting
        var answer = await tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, maxSessions: 3, cancellationToken: Ct);

        // Then the answer says there is room, from what the app measured against the limit it sent:
        // no working session of the three dispatched, and the machine's CPU and free memory
        Assert.True(answer.Capacity!.HasRoom);
        Assert.Empty(answer.Capacity.HeldBy);
        Assert.Equal(0, answer.Capacity.WorkingSessions);
        Assert.Equal(42.5, answer.Capacity.CpuPercent);
        Assert.Equal(7.25, answer.Capacity.FreeMemoryGb);
        Assert.Equal(3, answer.Capacity.Limits.Sessions);
    }

    [Fact]
    public async Task Own_limits()
    {
        // Given a Manager that checks in with a usage limit of 50%
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));
        var tools = new LoopToolsUnderTest(_register, _clock, _requests, _questions, new MeasuredCapacity(working: 0, usage: 60, cpu: 10, free: 16));

        // When plan usage reads 60%
        var answer = await tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, maxUsagePercent: 50, cancellationToken: Ct);

        // Then the answer says there is no room and names the usage limit
        Assert.False(answer.Capacity!.HasRoom);
        Assert.Equal(["usage"], answer.Capacity.HeldBy);
        Assert.Equal(50, answer.Capacity.Limits.UsagePercent);
    }

    [Fact]
    public async Task The_person_pauses_the_queue()
    {
        // Given a Manager at its usage limit
        // And two session requests in a paused queue
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));
        await _requests.SetPausedAsync(true, Ct);
        var tools = new LoopToolsUnderTest(_register, _clock, _requests, _questions, new MeasuredCapacity(working: 0, usage: 84, cpu: 10, free: 16));

        // When it checks in
        var answer = await tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);

        // Then the answer carries no session request waiting
        Assert.Equal(0, answer.Waiting!.SessionRequests);
        // And the Manager reads Listening
        var stored = (await _register.GetAsync("manager-session", Ct))!.CheckIn;
        Assert.Equal(LoopState.Listening, LoopSessions.StateAt(stored, LoopProcess.Alive, Noon));
    }

    [Fact]
    public async Task The_person_pauses_the_Manager()
    {
        // Given a Listening Manager, with a session request waiting for it
        var monitor = new LoopSessionMonitor(_register, clock: _clock);
        Assert.Null((await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct)).Command);
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));

        // When the person pauses it and it next checks in
        await monitor.SetCommandAsync("manager-session", LoopCommand.Pause, Ct);
        var paused = await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);

        // Then the answer carries pause
        Assert.Equal("pause", paused.Command);
        // And the Manager starts no request until an answer carries resume: the answer that hands
        // it the waiting request carries pause beside it, and the Manager does no work on pause.
        // The app holds no request back on pause — obeying it is the Manager's
        // (LoopSessionView: "it does no work and keeps checking in"); that pause holds on every
        // check-in until resume is A_paused_Manager_s_check_ins_carry_pause_until_it_is_resumed.
        Assert.Equal(1, paused.Waiting!.SessionRequests);
    }

    [Fact]
    public async Task A_paused_Manager_s_check_ins_carry_pause_until_it_is_resumed()
    {
        // Given a Manager the person paused
        var monitor = new LoopSessionMonitor(_register, clock: _clock);
        await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);
        await monitor.SetCommandAsync("manager-session", LoopCommand.Pause, Ct);

        // When it checks in twice, then the person resumes it and it checks in again
        var first = await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);
        var second = await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);
        await monitor.SetCommandAsync("manager-session", LoopCommand.Resume, Ct);
        var resumed = await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);

        // Then every check-in before the resume carries pause, and the one after carries resume
        Assert.Equal(["pause", "pause", "resume"], new[] { first.Command, second.Command, resumed.Command });
    }

    // --- The loop's limits and the app's reading (local ADR 0094 §13) ----------------------

    [Fact]
    public async Task A_check_in_without_limits_holds_the_default_limits()
    {
        await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);

        Assert.Equal(CapacityLimits.Default, (await _register.GetAsync("manager-session", Ct))!.CheckIn.Limits);
    }

    [Fact]
    public async Task Each_limit_the_loop_sends_replaces_its_default_alone()
    {
        await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, maxSessions: 2, minFreeMemoryGb: 8, cancellationToken: Ct);

        Assert.Equal(new CapacityLimits(2, 80, 80, 8), (await _register.GetAsync("manager-session", Ct))!.CheckIn.Limits);
    }

    [Theory]
    [InlineData(0, null, null, null)]
    [InlineData(null, 0.0, null, null)]
    [InlineData(null, 120.0, null, null)]
    [InlineData(null, null, -5.0, null)]
    [InlineData(null, null, null, -1.0)]
    public async Task A_check_in_with_a_limit_out_of_range_is_refused(int? maxSessions, double? maxUsage, double? maxCpu, double? minFree)
    {
        var refused = await Assert.ThrowsAsync<McpException>(() => _tools.CheckIn.CheckInAsync(
            "dispatcher", "manager-session", "listening", 5,
            maxSessions: maxSessions, maxUsagePercent: maxUsage, maxCpuPercent: maxCpu, minFreeMemoryGb: minFree,
            cancellationToken: Ct));

        Assert.Contains("loop.limits", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await _register.ListAsync(Ct));
    }

    /// <summary>The scenario "Plan usage holds the queue": the answer says there is no
    /// room, names the limit reached, and gives every figure beside the loop's limits.</summary>
    [Fact]
    public async Task A_dispatchers_answer_carries_the_capacity_reading_against_its_limits()
    {
        var reader = new MeasuredCapacity(working: 1, usage: 84, cpu: null, free: 11.5);
        var tools = new LoopToolsUnderTest(_register, _clock, _requests, _questions, reader);

        var answer = await tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, maxSessions: 2, maxUsagePercent: 70, cancellationToken: Ct);

        Assert.Equal(new CapacityLimits(2, 70, 80, 4), reader.AskedWith);
        Assert.Null(reader.AskedFor);

        var capacity = answer.Capacity;
        Assert.NotNull(capacity);
        Assert.False(capacity.HasRoom);
        Assert.Equal(["usage"], capacity.HeldBy);
        Assert.Equal(1, capacity.WorkingSessions);
        Assert.Equal(84, capacity.PlanUsagePercent);
        Assert.Null(capacity.CpuPercent);
        Assert.Equal(11.5, capacity.FreeMemoryGb);
        Assert.Equal(new LoopLimitsPayload(Sessions: 2, UsagePercent: 70, CpuPercent: 80, MinFreeGb: 4), capacity.Limits);
    }

    [Fact]
    public async Task Every_limit_reached_is_named_in_order_on_the_wire()
    {
        var tools = new LoopToolsUnderTest(_register, _clock, _requests, _questions, new MeasuredCapacity(working: 3, usage: 90, cpu: 95, free: 1));

        var answer = await tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);

        Assert.Equal(["sessions", "usage", "cpu", "memory"], answer.Capacity!.HeldBy);
    }

    /// <summary>The reading and the requests waiting are kept with the check-in, so the
    /// row reads Holding from what the app measured.</summary>
    [Fact]
    public async Task The_reading_and_the_work_waiting_are_stored_with_the_check_in()
    {
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));
        var tools = new LoopToolsUnderTest(_register, _clock, _requests, _questions, new MeasuredCapacity(working: 1, usage: 84, cpu: 30, free: 12));

        await tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);

        var stored = (await _register.GetAsync("manager-session", Ct))!.CheckIn;
        Assert.Equal(new CapacityReading(1, 84, 30, 12, CapacityLimits.Default), stored.Reading);
        Assert.Equal(2, stored.WorkWaiting);
        Assert.Equal(LoopState.Holding, LoopSessions.StateAt(stored, LoopProcess.Alive, Noon));
    }

    /// <summary>A paused queue hands out no request (local ADR 0094 §3), so nothing it holds
    /// is work waiting: none on the wire, none stored, and a reached limit holds nothing back.
    /// A pending delivery still counts — deliveries flow while the queue is paused.</summary>
    [Fact]
    public async Task A_paused_queue_has_no_work_waiting()
    {
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));
        await _requests.SetPausedAsync(true, Ct);
        _questions.AddPendingDelivery("asking-session", "Which branch?", "main", Noon);
        var tools = new LoopToolsUnderTest(_register, _clock, _requests, _questions, new MeasuredCapacity(working: 3, usage: 84, cpu: 30, free: 12));

        var answer = await tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, cancellationToken: Ct);

        Assert.Equal(new LoopWaitingPayload(SessionRequests: 0, Deliveries: 1), answer.Waiting);
        var stored = (await _register.GetAsync("manager-session", Ct))!.CheckIn;
        Assert.Equal(0, stored.WorkWaiting);
        Assert.Equal(LoopState.Listening, LoopSessions.StateAt(stored, LoopProcess.Alive, Noon));
    }

    [Fact]
    public async Task A_brain_tenders_answer_carries_no_capacity_and_nothing_is_measured()
    {
        var reader = new MeasuredCapacity(working: 3, usage: 90, cpu: 95, free: 1);
        var tools = new LoopToolsUnderTest(_register, _clock, _requests, _questions, reader);

        var answer = await tools.CheckIn.CheckInAsync("brain-tender", "brain-session", "working", 15, maxSessions: 5, cancellationToken: Ct);

        Assert.Null(answer.Capacity);
        Assert.Null(reader.AskedWith);
        Assert.Null((await _register.GetAsync("brain-session", Ct))!.CheckIn.Reading);
    }

    [Fact]
    public async Task With_no_capacity_reader_the_answer_carries_no_capacity()
    {
        var answer = await _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "holding", 5, cancellationToken: Ct);

        Assert.Null(answer.Capacity);
        Assert.Null((await _register.GetAsync("manager-session", Ct))!.CheckIn.Reading);
    }

    /// <summary>A queue that cannot be read never costs the loop its check-in: it is recorded,
    /// the work waiting reads unknown, and the loop's own word decides Holding.</summary>
    [Theory]
    [InlineData("holding", LoopState.Holding)]
    [InlineData("listening", LoopState.Listening)]
    public async Task A_check_in_is_recorded_when_the_queue_cannot_be_read(string state, LoopState expected)
    {
        var tools = new LoopToolsUnderTest(_register, _clock, new UnreadableRequests(), new UnreadableQuestions(), new MeasuredCapacity(working: 3, usage: 84, cpu: 30, free: 12));

        var answer = await tools.CheckIn.CheckInAsync("dispatcher", "manager-session", state, 5, cancellationToken: Ct);

        Assert.Equal(new LoopWaitingPayload(SessionRequests: 0, Deliveries: 0), answer.Waiting);
        Assert.NotNull(answer.Capacity);

        var stored = (await _register.GetAsync("manager-session", Ct))!.CheckIn;
        Assert.Null(stored.WorkWaiting);
        Assert.NotNull(stored.Reading);
        Assert.Equal(expected, LoopSessions.StateAt(stored, LoopProcess.Alive, Noon));
    }

    [Fact]
    public async Task A_check_in_is_recorded_when_the_capacity_cannot_be_measured()
    {
        _requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon));
        var tools = new LoopToolsUnderTest(_register, _clock, _requests, _questions, new UnmeasurableCapacity());

        var answer = await tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "holding", 5, cancellationToken: Ct);

        Assert.Null(answer.Capacity);
        Assert.Equal(1, answer.Waiting!.SessionRequests);

        var stored = (await _register.GetAsync("manager-session", Ct))!.CheckIn;
        Assert.Null(stored.Reading);
        Assert.Equal(1, stored.WorkWaiting);
        Assert.Equal(LoopState.Holding, LoopSessions.StateAt(stored, LoopProcess.Alive, Noon));
    }

    /// <summary>With no queue composed nothing says whether work waits, so a reading with
    /// no room does not turn a holding loop Listening.</summary>
    [Fact]
    public async Task With_no_queue_composed_the_work_waiting_is_unknown_and_the_loops_word_decides()
    {
        var tools = new LoopToolsUnderTest(_register, _clock, capacity: new MeasuredCapacity(working: 3, usage: 84, cpu: 30, free: 12));

        await tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "holding", 5, cancellationToken: Ct);

        var stored = (await _register.GetAsync("manager-session", Ct))!.CheckIn;
        Assert.Null(stored.WorkWaiting);
        Assert.Equal(LoopState.Holding, LoopSessions.StateAt(stored, LoopProcess.Alive, Noon));
    }

    [Theory]
    [InlineData("manager", "listening", 5, "loop.kind")]
    [InlineData("dispatcher", "sleeping", 5, "loop.state")]
    [InlineData("dispatcher", "listening", 0, "loop.check_in")]
    [InlineData("dispatcher", "listening", 1441, "loop.check_in")]
    public async Task A_check_in_with_a_part_it_cannot_read_is_refused(string kind, string state, int heartbeat, string code)
    {
        var refused = await Assert.ThrowsAsync<McpException>(() => _tools.CheckIn.CheckInAsync(kind, "manager-session", state, heartbeat, cancellationToken: Ct));

        Assert.Contains(code, refused.Message, StringComparison.Ordinal);
        Assert.Empty(await _register.ListAsync(Ct));
    }

    [Theory]
    [InlineData("project-manager", null)]
    [InlineData("project-manager", "  ")]
    [InlineData("project-manager", "Backlog")]
    [InlineData("project-manager", "JSdotNet/Backlog/extra")]
    [InlineData("project-manager", "/Backlog")]
    [InlineData("dispatcher", "JSdotNet/Backlog")]
    [InlineData("brain-tender", "JSdotNet/Backlog")]
    public async Task A_project_manager_checks_in_with_one_repository_and_no_other_loop_names_one(string kind, string? repository)
    {
        var refused = await Assert.ThrowsAsync<McpException>(() => _tools.CheckIn.CheckInAsync(kind, "loop-session", "listening", 10, repository: repository, cancellationToken: Ct));

        Assert.Contains("loop.repository", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await _register.ListAsync(Ct));
    }

    [Fact]
    public async Task A_project_manager_with_no_limits_reader_is_recorded_with_its_repository_and_holds_nothing()
    {
        var answer = await _tools.CheckIn.CheckInAsync("project-manager", "pm-session", "holding", 10, repository: "JSdotNet/Backlog", cancellationToken: Ct);

        Assert.Equal("project-manager", answer.Kind);
        Assert.Equal("JSdotNet/Backlog", answer.Repository);
        Assert.Null(answer.Waiting);
        Assert.Null(answer.Capacity);
        Assert.Null(answer.Limits);

        var reading = Assert.Single(await new LoopSessionMonitor(_register, clock: _clock).ReadAsync(Ct));
        Assert.Equal(LoopState.Listening, reading.State);
        Assert.Equal("JSdotNet/Backlog", reading.Loop.CheckIn.Repository);
    }

    [Theory]
    [InlineData(null, null, true, true)]
    [InlineData(true, true, true, true)]
    [InlineData(false, null, false, true)]
    [InlineData(null, false, true, false)]
    [InlineData(false, false, false, false)]
    public async Task A_project_manager_takes_questions_and_gates_unless_its_check_in_says_no(
        bool? answersQuestions, bool? decidesGates, bool questionsRecorded, bool gatesRecorded)
    {
        await _tools.CheckIn.CheckInAsync(
            "project-manager", "pm-session", "listening", 10, repository: "JSdotNet/Backlog",
            answersQuestions: answersQuestions, decidesGates: decidesGates, cancellationToken: Ct);

        var stored = (await _register.GetAsync("pm-session", Ct))!.CheckIn;
        Assert.Equal((questionsRecorded, gatesRecorded), (stored.AnswersQuestions, stored.DecidesGates));
    }

    [Fact]
    public async Task A_dispatcher_says_it_answers_no_questions()
    {
        var refused = await Assert.ThrowsAsync<McpException>(() => _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 10, answersQuestions: false, cancellationToken: Ct));

        Assert.Contains("loop.project_manager_only", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await _register.ListAsync(Ct));
    }

    [Theory]
    [InlineData("dispatcher", true, null)]
    [InlineData("dispatcher", null, false)]
    [InlineData("dispatcher", null, true)]
    [InlineData("brain-tender", false, null)]
    [InlineData("brain-tender", true, null)]
    [InlineData("brain-tender", null, false)]
    [InlineData("brain-tender", null, true)]
    public async Task No_other_loop_says_whether_it_takes_questions_or_gates(string kind, bool? answersQuestions, bool? decidesGates)
    {
        var refused = await Assert.ThrowsAsync<McpException>(() => _tools.CheckIn.CheckInAsync(
            kind, "loop-session", "listening", 10, answersQuestions: answersQuestions, decidesGates: decidesGates, cancellationToken: Ct));

        Assert.Contains("loop.project_manager_only", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await _register.ListAsync(Ct));
    }

    [Theory]
    [InlineData(null, null, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(false, null, true, false)]
    [InlineData(null, false, false, true)]
    [InlineData(false, false, true, true)]
    public async Task A_check_in_releases_what_is_held_of_the_work_it_says_no_to(
        bool? answersQuestions, bool? decidesGates, bool questionsReleased, bool gatesReleased)
    {
        var questions = new HeldForProjectManager(ProjectManagerDuty.Questions, _register, _clock);
        var gates = new HeldForProjectManager(ProjectManagerDuty.Gates, _register, _clock);
        var tools = new LoopToolsUnderTest(_register, _clock, holds: [questions, gates]);

        await tools.CheckIn.CheckInAsync(
            "project-manager", "pm-session", "listening", 10, repository: " JSdotNet/Backlog ",
            answersQuestions: answersQuestions, decidesGates: decidesGates, cancellationToken: Ct);

        Assert.Equal(questionsReleased ? ["JSdotNet/Backlog"] : [], questions.Released);
        Assert.Equal(gatesReleased ? ["JSdotNet/Backlog"] : [], gates.Released);
    }

    /// <summary>Work asked for while the release runs is not held again.</summary>
    [Fact]
    public async Task A_check_in_is_recorded_before_it_releases_what_is_held()
    {
        var questions = new HeldForProjectManager(ProjectManagerDuty.Questions, _register, _clock);
        var tools = new LoopToolsUnderTest(_register, _clock, holds: [questions]);
        await tools.CheckIn.CheckInAsync("project-manager", "pm-session", "listening", 10, repository: "JSdotNet/Backlog", cancellationToken: Ct);

        await tools.CheckIn.CheckInAsync("project-manager", "pm-session", "listening", 10, repository: "JSdotNet/Backlog", answersQuestions: false, cancellationToken: Ct);

        Assert.Equal([null], questions.TickAtRelease);
    }

    /// <summary>A release that times out is no cancellation of the check-in.</summary>
    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(TaskCanceledException))]
    public async Task A_release_that_fails_costs_neither_the_check_in_nor_the_other_release(Type failure)
    {
        var questions = new HeldForProjectManager(ProjectManagerDuty.Questions, _register, _clock) { Failure = (Exception)Activator.CreateInstance(failure)! };
        var gates = new HeldForProjectManager(ProjectManagerDuty.Gates, _register, _clock);
        var tools = new LoopToolsUnderTest(_register, _clock, holds: [questions, gates]);

        var answer = await tools.CheckIn.CheckInAsync(
            "project-manager", "pm-session", "listening", 10, repository: "JSdotNet/Backlog", answersQuestions: false, decidesGates: false, cancellationToken: Ct);

        Assert.Equal("pm-session", answer.SessionId);
        Assert.False((await _register.GetAsync("pm-session", Ct))!.CheckIn.AnswersQuestions);
        Assert.Equal(["JSdotNet/Backlog"], gates.Released);
    }

    [Fact]
    public async Task A_check_in_with_no_session_or_a_negative_count_is_refused()
    {
        await Assert.ThrowsAsync<McpException>(() => _tools.CheckIn.CheckInAsync("dispatcher", "  ", "listening", 5, cancellationToken: Ct));
        await Assert.ThrowsAsync<McpException>(() => _tools.CheckIn.CheckInAsync("dispatcher", "manager-session", "listening", 5, requests: -1, cancellationToken: Ct));

        Assert.Empty(await _register.ListAsync(Ct));
    }

    /// <summary>What another context holds for a project manager: remembers which repositories it
    /// was released for, and the tick it would have held new work for at that moment.</summary>
    private sealed class HeldForProjectManager(ProjectManagerDuty duty, ILoopRegister register, TimeProvider clock) : IProjectManagerHolds
    {
        public ProjectManagerDuty Duty => duty;

        public Exception? Failure { get; init; }

        public List<string> Released { get; } = [];

        public List<TimeSpan?> TickAtRelease { get; } = [];

        public async Task<int> ReleaseAsync(string repository, CancellationToken cancellationToken = default)
        {
            TickAtRelease.Add(await new LoopRegisterProjectManagerPresence(register, clock).TickForAsync(repository, duty, cancellationToken));
            if (Failure is not null) throw Failure;

            Released.Add(repository);
            return 1;
        }
    }

    /// <summary>A capacity reader at the boundary — the machine's load and the plan usage
    /// Claude reports — answering fixed figures and remembering what it was asked with.</summary>
    private sealed class MeasuredCapacity(int? working, double? usage, double? cpu, double? free) : ICapacityReader
    {
        public CapacityLimits? AskedWith { get; private set; }

        public string? AskedFor { get; private set; }

        public Task<CapacityReading> ReadAsync(CapacityLimits limits, string? dispatcher = null, PlanUsageAccount? account = null, CancellationToken cancellationToken = default)
        {
            AskedWith = limits;
            AskedFor = dispatcher;

            return Task.FromResult(new CapacityReading(working, usage, cpu, free, limits));
        }
    }

    /// <summary>The machine's load, as measured.</summary>
    private sealed class HeldLoad(MachineLoad load) : IMachineLoad
    {
        public Task<MachineLoad> ReadAsync(CancellationToken cancellationToken = default) => Task.FromResult(load);
    }

    /// <summary>A capacity reader whose store fails, breaking its own never-throws contract.</summary>
    private sealed class UnmeasurableCapacity : ICapacityReader
    {
        public Task<CapacityReading> ReadAsync(CapacityLimits limits, string? dispatcher = null, PlanUsageAccount? account = null, CancellationToken cancellationToken = default) =>
            throw new IOException("database is locked");
    }

    /// <summary>A session request queue whose database cannot be read.</summary>
    // Differs from InMemorySessionRequestStore: every read throws, as an unreadable database does.
    private sealed class UnreadableRequests : ISessionRequestStore
    {
        private static IOException Locked => new("database is locked");

        public Task<SessionRequest> RequestAsync(SessionRequest candidate, CancellationToken cancellationToken = default) => throw Locked;

        public Task<SessionRequest?> GetAsync(Guid id, CancellationToken cancellationToken = default) => throw Locked;

        public Task<IReadOnlyList<SessionRequest>> ListAsync(SessionRequestState? state = null, CancellationToken cancellationToken = default) => throw Locked;

        public Task<SessionRequest?> NextAsync(CancellationToken cancellationToken = default) => throw Locked;

        public Task<SessionRequestOutcome> ClaimAsync(Guid id, string dispatcher, CancellationToken cancellationToken = default) => throw Locked;

        public Task<SessionRequestOutcome> ReleaseAsync(Guid id, string dispatcher, CancellationToken cancellationToken = default) => throw Locked;

        public Task<SessionRequestOutcome> ReportStartedAsync(Guid id, string dispatcher, string sessionId, CancellationToken cancellationToken = default) => throw Locked;

        public Task<SessionRequestOutcome> CancelAsync(Guid id, CancellationToken cancellationToken = default) => throw Locked;

        public Task<SessionRequestOutcome> MoveAsync(Guid id, int toIndex, CancellationToken cancellationToken = default) => throw Locked;

        public Task<IReadOnlyList<SessionRequest>> LinkAsync(Guid entryId, IReadOnlyCollection<string> planTags, string sessionId, CancellationToken cancellationToken = default) => throw Locked;

        public Task<bool> IsPausedAsync(CancellationToken cancellationToken = default) => throw Locked;

        public Task SetPausedAsync(bool paused, CancellationToken cancellationToken = default) => throw Locked;
    }

    /// <summary>A question relay store whose database cannot be read.</summary>
    // Differs from HeldWaitingQuestions: every read throws, as an unreadable database does.
    private sealed class UnreadableQuestions : IWaitingQuestionStore
    {
        private static IOException Locked => new("database is locked");

        public Task<WaitingQuestion> RegisterAsync(WaitingQuestion candidate, CancellationToken cancellationToken = default) => throw Locked;

        public Task<WaitingQuestion?> GetAsync(Guid id, CancellationToken cancellationToken = default) => throw Locked;

        public Task<IReadOnlyList<WaitingQuestion>> ListAsync(bool openOnly = false, CancellationToken cancellationToken = default) => throw Locked;

        public Task<WaitingQuestionOutcome> ChangeAsync(Guid id, Func<WaitingQuestion, WaitingQuestionOutcome> transition, CancellationToken cancellationToken = default) => throw Locked;
    }
}
