using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.UnitTests.Mcp;
using Backlog.Tests;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// A question goes to the project manager first (local ADR 0094 §17): while one is checked in for
/// the session's repository, the relay holds the question from the person for one of its ticks,
/// the project manager reads and answers it as a held question, and unanswered it routes by
/// presence once the tick ends (ADR 0094 §8). With no project manager nothing changes.
/// </summary>
public sealed class ProjectManagerFirstTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan NotifyAfter = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(5);
    private const string Repository = "JSdotNet/Backlog";

    private static readonly RelayQuestion Pick = new(
        "Which database should the cache use?",
        "Database",
        [new RelayOption("SQLite", "A local file"), new RelayOption("Postgres", "A server")]);

    private readonly FakeTimeProvider _clock = new(Noon);
    private readonly RecordingNotifications _notifications = new();
    private readonly HeldWaitingQuestions _store = new();
    private readonly AwayPresence _presence = new() { IsAway = true };
    private readonly InMemoryLoopRegister _loops;
    private readonly QuestionRelay _relay;
    private bool _notificationsOn = true;

    public ProjectManagerFirstTests()
    {
        _loops = new InMemoryLoopRegister(_clock);
        var sessions = new StubSessionSource(SessionIn("session-1", Repository), SessionIn("session-other", "JSdotNet/Other"));
        var managers = new LoopRegisterProjectManagerPresence(_loops, _clock);

        _relay = new QuestionRelay(_store, _presence, () => NotifyAfter, () => _notifications, _clock, available: () => _notificationsOn, sessions: () => sessions, projectManagers: () => managers);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void A_tick_holds_a_question_asked_while_away_for_that_tick()
    {
        var asked = WaitingQuestions.Ask("session-1", "toolu_1", [Pick], isAway: true, NotifyAfter, Noon, projectManagerTick: Tick);

        Assert.Equal(WaitingQuestionRoute.Backlog, asked.Route);
        Assert.Equal(Noon + Tick, asked.EscalateAt);
    }

    [Fact]
    public void A_tick_shorter_than_the_notify_delay_leaves_the_keyboard_route_as_it_was()
    {
        var asked = WaitingQuestions.Ask("session-1", "toolu_1", [Pick], isAway: false, NotifyAfter, Noon, projectManagerTick: Tick);

        Assert.Equal(Noon + NotifyAfter, asked.EscalateAt);
    }

    [Fact]
    public async Task With_a_project_manager_checked_in_the_question_is_held_from_the_person_for_its_tick()
    {
        await CheckInAsync(Repository);

        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        Assert.Equal(WaitingQuestionState.InSession, asked.State);
        Assert.Empty(_notifications.Published);

        var held = Assert.Single(await ((IHeldQuestions)_relay).ListAsync(Ct));
        Assert.Equal(asked.Id, held.Id);
        Assert.Equal("session-1", held.SessionId);
        Assert.Equal(Noon + Tick, held.HeldUntil);

        _clock.Advance(Tick - TimeSpan.FromSeconds(1));
        Assert.Equal(0, await _relay.EscalateDueAsync(Ct));
        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task Unanswered_after_the_tick_it_routes_by_presence_and_reaches_the_person()
    {
        await CheckInAsync(Repository);
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        _clock.Advance(Tick);

        Assert.Equal(1, await _relay.EscalateDueAsync(Ct));
        Assert.Single(_notifications.Published);
        Assert.Equal(WaitingQuestionState.Notified, (await _relay.GetAsync(asked.Id, Ct))!.State);
        Assert.Empty(await ((IHeldQuestions)_relay).ListAsync(Ct));
    }

    [Fact]
    public async Task With_no_project_manager_checked_in_nothing_changes()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        Assert.Equal(WaitingQuestionState.Notified, asked.State);
        Assert.Single(_notifications.Published);
    }

    [Fact]
    public async Task A_project_manager_of_another_repository_holds_nothing()
    {
        await CheckInAsync("JSdotNet/Other");

        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        Assert.Equal(WaitingQuestionState.Notified, asked.State);
    }

    [Fact]
    public async Task The_project_managers_answer_becomes_a_delivery_and_the_person_is_never_asked()
    {
        await CheckInAsync(Repository);
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        var answer = await ((IHeldQuestions)_relay).AnswerAsync(asked.Id, ["option-2"], null, "The plan names Postgres.", Ct);

        var taken = Assert.IsType<Ok<HeldAnswer>>(answer!.Value.Value).Value;
        Assert.Equal(["option-2"], taken.ChoiceIds);
        var stored = (await _relay.GetAsync(asked.Id, Ct))!;
        Assert.Equal(WaitingQuestionState.Answered, stored.State);
        Assert.Equal(AnswerDeliveryState.Pending, stored.Delivery);
        Assert.Equal("Postgres", stored.Answers[0]!.Choices[0]);

        _clock.Advance(Tick);
        Assert.Equal(0, await _relay.EscalateDueAsync(Ct));
        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task An_answer_that_does_not_fit_the_question_is_refused_and_it_stays_held()
    {
        await CheckInAsync(Repository);
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        var answer = await ((IHeldQuestions)_relay).AnswerAsync(asked.Id, ["option-7"], null, null, Ct);

        Assert.Equal("relay.answers_invalid", Assert.IsType<Failure>(answer!.Value.Value).Error.Code);
        Assert.Single(await ((IHeldQuestions)_relay).ListAsync(Ct));
    }

    /// <summary>A question published to the person is theirs: its notification is no held
    /// question, and its own id is refused, saying to pass it on.</summary>
    [Fact]
    public async Task A_question_already_published_is_not_held()
    {
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        Assert.Null(await ((IHeldQuestions)_relay).AnswerAsync(asked.NotificationIds[0], ["option-1"], null, null, Ct));
        Assert.Equal("relay.hold_ended", Assert.IsType<Failure>((await ((IHeldQuestions)_relay).AnswerAsync(asked.Id, ["option-1"], null, null, Ct))!.Value.Value).Error.Code);
    }

    /// <summary>The project manager is asked first for one tick (local ADR 0094 §17): once it has
    /// passed the question is the person's — due, or published — and a late answer is refused,
    /// saying to pass it on, and changes nothing.</summary>
    [Fact]
    public async Task Once_its_hold_has_ended_the_project_managers_answer_is_refused_and_the_question_stays_the_persons()
    {
        await CheckInAsync(Repository);
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        _clock.Advance(Tick);
        await CheckInAsync(Repository);

        // Due to the person, not yet published: no longer held.
        Assert.Empty(await ((IHeldQuestions)_relay).ListAsync(Ct));
        var due = Assert.IsType<Failure>((await ((IHeldQuestions)_relay).AnswerAsync(asked.Id, ["option-2"], null, null, Ct))!.Value.Value).Error;
        Assert.Equal("relay.hold_ended", due.Code);
        Assert.Contains("pass it on to the person", due.Message, StringComparison.Ordinal);
        Assert.Null((await _relay.GetAsync(asked.Id, Ct))!.Answers[0]);

        // Published: still refused, and the person's notification stands.
        Assert.Equal(1, await _relay.EscalateDueAsync(Ct));
        var published = Assert.IsType<Failure>((await ((IHeldQuestions)_relay).AnswerAsync(asked.Id, ["option-2"], null, null, Ct))!.Value.Value).Error;
        Assert.Equal("relay.hold_ended", published.Code);
        Assert.Empty(_notifications.ClosedById);
        Assert.Equal(WaitingQuestionState.Notified, (await _relay.GetAsync(asked.Id, Ct))!.State);
    }

    [Fact]
    public async Task A_part_the_project_manager_answered_is_taken_back_from_the_person_once_published()
    {
        var size = new RelayQuestion("Which size?", "Size", [new RelayOption("Small"), new RelayOption("Large")]);
        await CheckInAsync(Repository);
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick, size], Ct)).Value).Value;
        var parts = await ((IHeldQuestions)_relay).ListAsync(Ct);
        Assert.Equal(2, parts.Count);

        await ((IHeldQuestions)_relay).AnswerAsync(parts[0].Id, ["option-2"], null, null, Ct);
        Assert.Single(await ((IHeldQuestions)_relay).ListAsync(Ct));

        _clock.Advance(Tick);
        Assert.Equal(1, await _relay.EscalateDueAsync(Ct));

        var notified = (await _relay.GetAsync(asked.Id, Ct))!;
        Assert.Equal(WaitingQuestionState.Notified, notified.State);
        Assert.Equal([(notified.NotificationIds[0], (string?)QuestionRelay.AnsweredByProjectManager)], _notifications.ClosedById);
        Assert.Equal("Postgres", notified.Answers[0]!.Choices[0]);
    }

    [Fact]
    public async Task A_question_waiting_in_the_session_with_no_project_manager_is_not_held_for_one()
    {
        _presence.IsAway = false;
        var asked = Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync("session-1", "toolu_1", [Pick], Ct)).Value).Value;

        Assert.Equal(WaitingQuestionState.InSession, asked.State);
        Assert.Empty(await ((IHeldQuestions)_relay).ListAsync(Ct));
        Assert.Null(await ((IHeldQuestions)_relay).AnswerAsync(asked.Id, ["option-1"], null, null, Ct));

        // A project manager that stops checking in no longer holds what it was given.
        await CheckInAsync(Repository);
        Assert.Single(await ((IHeldQuestions)_relay).ListAsync(Ct));
        await _loops.SetCommandAsync("pm-1", LoopCommand.Stop, Ct);
        Assert.Empty(await ((IHeldQuestions)_relay).ListAsync(Ct));
    }

    [Fact]
    public async Task A_check_in_that_does_not_say_whether_it_answers_questions()
    {
        await ProjectManagerChecksInAsync();

        var asked = await AskAsync("session-1");

        Assert.Equal(WaitingQuestionState.InSession, asked.State);
        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task A_project_manager_that_takes_no_questions()
    {
        await ProjectManagerChecksInAsync(answersQuestions: false);

        var asked = await AskAsync("session-1");

        Assert.Equal(WaitingQuestionState.Notified, asked.State);
        Assert.Single(_notifications.Published);
        Assert.Empty(await ((IHeldQuestions)_relay).ListAsync(Ct));
    }

    [Fact]
    public async Task A_project_manager_that_stops_taking_questions()
    {
        await ProjectManagerChecksInAsync();
        var asked = await AskAsync("session-1");

        await ProjectManagerChecksInAsync(answersQuestions: false);

        Assert.Equal(WaitingQuestionState.Notified, (await _relay.GetAsync(asked.Id, Ct))!.State);
        Assert.Single(_notifications.Published);
    }

    /// <summary>A second no, and the tick the question was held for, publish nothing more.</summary>
    [Fact]
    public async Task A_released_question_reaches_the_person_once()
    {
        await ProjectManagerChecksInAsync();
        await AskAsync("session-1");
        await ProjectManagerChecksInAsync(answersQuestions: false);

        await ProjectManagerChecksInAsync(answersQuestions: false);
        _clock.Advance(Tick);
        await _relay.EscalateDueAsync(Ct);

        Assert.Single(_notifications.Published);
    }

    [Fact]
    public async Task With_no_questions_taken_one_asked_at_the_keyboard_waits_out_the_notify_delay_and_is_offered_to_nobody()
    {
        _presence.IsAway = false;
        await ProjectManagerChecksInAsync(answersQuestions: false, heartbeatMinutes: 30);

        await AskAsync("session-1");

        await AssertItWaitsOutTheNotifyDelayAsync();
    }

    [Fact]
    public async Task A_released_question_asked_at_the_keyboard_waits_out_the_notify_delay_and_is_offered_to_nobody()
    {
        _presence.IsAway = false;
        await ProjectManagerChecksInAsync(heartbeatMinutes: 30);
        await AskAsync("session-1");

        await ProjectManagerChecksInAsync(answersQuestions: false, heartbeatMinutes: 30);

        await AssertItWaitsOutTheNotifyDelayAsync();
    }

    [Fact]
    public async Task Another_repositorys_question_stays_held_when_a_project_manager_stops_taking_questions()
    {
        await ProjectManagerChecksInAsync();
        await ProjectManagerChecksInAsync(session: "pm-other", repository: "JSdotNet/Other");
        var other = await AskAsync("session-other");

        await ProjectManagerChecksInAsync(answersQuestions: false);

        Assert.Equal(WaitingQuestionState.InSession, (await _relay.GetAsync(other.Id, Ct))!.State);
        Assert.Equal(other.Id, Assert.Single(await ((IHeldQuestions)_relay).ListAsync(Ct)).Id);
    }

    [Fact]
    public async Task A_project_manager_that_decides_no_gates_still_gets_the_questions()
    {
        await ProjectManagerChecksInAsync();
        var asked = await AskAsync("session-1");

        await ProjectManagerChecksInAsync(decidesGates: false);

        Assert.Equal(asked.Id, Assert.Single(await ((IHeldQuestions)_relay).ListAsync(Ct)).Id);
        Assert.Empty(_notifications.Published);
    }

    /// <summary>The repository is matched without regard to case, as the hold was.</summary>
    [Fact]
    public async Task A_release_matches_the_repository_whatever_its_case()
    {
        await ProjectManagerChecksInAsync();
        await AskAsync("session-1");

        await ProjectManagerChecksInAsync(answersQuestions: false, repository: Repository.ToUpperInvariant());

        Assert.Single(_notifications.Published);
    }

    [Fact]
    public async Task With_the_notifications_flag_off_a_release_publishes_nothing_until_the_flag_is_on()
    {
        await ProjectManagerChecksInAsync();
        await AskAsync("session-1");

        _notificationsOn = false;
        await ProjectManagerChecksInAsync(answersQuestions: false);
        Assert.Empty(_notifications.Published);

        _notificationsOn = true;
        await ProjectManagerChecksInAsync(answersQuestions: false);
        Assert.Single(_notifications.Published);
    }

    private async Task AssertItWaitsOutTheNotifyDelayAsync()
    {
        Assert.Empty(await ((IHeldQuestions)_relay).ListAsync(Ct));

        _clock.Advance(NotifyAfter - TimeSpan.FromSeconds(1));
        Assert.Equal(0, await _relay.EscalateDueAsync(Ct));

        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, await _relay.EscalateDueAsync(Ct));
    }

    private async Task<WaitingQuestion> AskAsync(string sessionId) =>
        Assert.IsType<Ok<WaitingQuestion>>((await _relay.AskAsync(sessionId, $"toolu_{sessionId}", [Pick], Ct)).Value).Value;

    /// <summary>A <c>check_in</c> as a project manager sends it, over the relay's own holds.</summary>
    private Task ProjectManagerChecksInAsync(
        bool? answersQuestions = null,
        bool? decidesGates = null,
        string session = "pm-1",
        string repository = Repository,
        int heartbeatMinutes = 5) =>
        new LoopToolsUnderTest(_loops, _clock, holds: [_relay]).CheckIn.CheckInAsync(
            "project-manager", session, "listening", heartbeatMinutes, repository: repository,
            answersQuestions: answersQuestions, decidesGates: decidesGates, cancellationToken: Ct);

    private static AgentSession SessionIn(string id, string repository) =>
        new(id, AgentSessionKind.Claude, "machine", "PC", id, @"D:\work", null, null, Noon, Noon, AgentSessionState.Running, null, AgentSessionOrigin.Local)
        {
            ResolvedRepository = repository,
        };

    [Fact]
    public async Task A_stopped_or_stalled_project_manager_holds_nothing()
    {
        await CheckInAsync(Repository);
        await _loops.SetCommandAsync("pm-1", LoopCommand.Stop, Ct);

        Assert.Null(await new LoopRegisterProjectManagerPresence(_loops, _clock).TickForAsync(Repository, ProjectManagerDuty.Questions, Ct));

        await _loops.SetCommandAsync("pm-1", LoopCommand.Resume, Ct);
        Assert.Equal(Tick, await new LoopRegisterProjectManagerPresence(_loops, _clock).TickForAsync(Repository.ToUpperInvariant(), ProjectManagerDuty.Questions, Ct));

        _clock.Advance(TimeSpan.FromHours(2));
        Assert.Null(await new LoopRegisterProjectManagerPresence(_loops, _clock).TickForAsync(Repository, ProjectManagerDuty.Questions, Ct));
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(false, true, false, true)]
    [InlineData(true, false, true, false)]
    [InlineData(false, false, false, false)]
    public async Task A_project_manager_has_a_tick_only_for_the_work_it_takes_and_is_present_all_the_same(
        bool answersQuestions, bool decidesGates, bool holdsQuestions, bool holdsGates)
    {
        var presence = new LoopRegisterProjectManagerPresence(_loops, _clock);

        await _loops.CheckInAsync(ProjectManager(Repository) with { AnswersQuestions = answersQuestions, DecidesGates = decidesGates }, Ct);

        Assert.Equal(holdsQuestions ? Tick : null, await presence.TickForAsync(Repository, ProjectManagerDuty.Questions, Ct));
        Assert.Equal(holdsGates ? Tick : null, await presence.TickForAsync(Repository, ProjectManagerDuty.Gates, Ct));
        Assert.Equal("pm-1", await presence.SessionForAsync(Repository, Ct));
    }

    /// <summary>The session a project manager decides from is the one its tick is read of.</summary>
    [Fact]
    public async Task The_checked_in_project_managers_session_is_the_one_that_checks_in()
    {
        var presence = new LoopRegisterProjectManagerPresence(_loops, _clock);
        Assert.Null(await presence.SessionForAsync(Repository, Ct));

        await CheckInAsync(Repository);
        Assert.Equal("pm-1", await presence.SessionForAsync(Repository.ToUpperInvariant(), Ct));
        Assert.Null(await presence.SessionForAsync("JSdotNet/Other", Ct));

        await _loops.SetCommandAsync("pm-1", LoopCommand.Stop, Ct);
        Assert.Null(await presence.SessionForAsync(Repository, Ct));
    }

    [Fact]
    public void A_session_started_from_an_entry_or_plan_request_carries_the_queue_approval()
    {
        var entry = Guid.NewGuid();
        var queued = SessionRequests.ForEntry(entry, Repository, @"D:\Repos\Backlog", Noon) with { SessionId = "session-1", State = SessionRequestState.Started };
        var planQueued = SessionRequests.ForPlan("+orchestrator-pm-roles", Repository, @"D:\Repos\Backlog", Noon.AddMinutes(1));

        var plan = planQueued with { SessionId = "plan-session", State = SessionRequestState.Started };

        var bySession = ProjectManagers.QueueApprovalOf([queued], ["session-1"]);
        var byPlan = ProjectManagers.QueueApprovalOf([plan], ["child-1"], ["#orchestrator-pm-roles"], Noon.AddMinutes(5), session => session == "plan-session");

        Assert.Equal(queued.Id, bySession!.RequestId);
        Assert.Equal(Noon, bySession.ApprovedAt);
        Assert.Equal(SessionRequestKind.Plan, byPlan!.Kind);
    }

    [Fact]
    public void A_fixer_a_ship_block_or_a_cancelled_request_carries_no_queue_approval()
    {
        var entry = Guid.NewGuid();
        var cancelled = SessionRequests.ForEntry(entry, Repository, @"D:\Repos\Backlog", Noon) with { State = SessionRequestState.Cancelled };
        var ship = SessionRequests.ForShip(entry, new ShipRequestTarget("pr-merge-ready", 12, "abc1234"), Repository, @"D:\Repos\Backlog", Noon) with { SessionId = "ship-1" };

        Assert.Null(ProjectManagers.QueueApprovalOf([cancelled, ship], ["fixer-1"]));
        Assert.Null(ProjectManagers.QueueApprovalOf([cancelled, ship], ["ship-1"]));
    }

    /// <summary>The approval is the click that started the run: an older request for the same
    /// entry, whose session ran an earlier run, approves no later run of it.</summary>
    [Fact]
    public void An_old_request_for_the_same_entry_approves_no_later_run_of_it()
    {
        var entry = Guid.NewGuid();
        var old = SessionRequests.ForEntry(entry, Repository, @"D:\Repos\Backlog", Noon.AddDays(-7)) with { SessionId = "session-old", State = SessionRequestState.Linked };
        var unstarted = SessionRequests.ForEntry(entry, Repository, @"D:\Repos\Backlog", Noon);

        Assert.Null(ProjectManagers.QueueApprovalOf([old, unstarted], ["session-later"], runStartedAt: Noon.AddHours(1), isRunning: _ => true));
        Assert.Equal(old.Id, ProjectManagers.QueueApprovalOf([old, unstarted], ["session-old"])!.RequestId);
    }

    /// <summary>A plan request covers its entries' child runs only while its session still runs the
    /// plan, and only runs started after the click.</summary>
    [Fact]
    public void A_plan_request_approves_only_the_runs_its_running_session_started_after_the_click()
    {
        var plan = SessionRequests.ForPlan("+orchestrator-pm-roles", Repository, @"D:\Repos\Backlog", Noon) with { SessionId = "plan-session", State = SessionRequestState.Linked };
        string[] tags = ["+orchestrator-pm-roles"];

        Assert.NotNull(ProjectManagers.QueueApprovalOf([plan], ["child-1"], tags, Noon.AddMinutes(10), session => session == "plan-session"));
        Assert.Null(ProjectManagers.QueueApprovalOf([plan], ["child-1"], tags, Noon.AddMinutes(10), _ => false));
        Assert.Null(ProjectManagers.QueueApprovalOf([plan], ["child-1"], tags, Noon.AddMinutes(-10), _ => true));
        Assert.Null(ProjectManagers.QueueApprovalOf([plan], ["child-1"], tags, Noon.AddMinutes(10)));
        Assert.Null(ProjectManagers.QueueApprovalOf([plan], ["child-1"], ["+another-plan"], Noon.AddMinutes(10), _ => true));
    }

    /// <summary>A dispatcher in Claude Desktop reports the desktop app's session id, while a run
    /// names its session by the transcript's: the inventory ties the two.</summary>
    [Fact]
    public void A_request_reported_with_its_desktop_session_id_approves_the_run_its_transcript_id_names()
    {
        var entry = SessionRequests.ForEntry(Guid.NewGuid(), Repository, @"D:\Repos\Backlog", Noon) with { SessionId = "local_entry", State = SessionRequestState.Linked };
        var plan = SessionRequests.ForPlan("+orchestrator-pm-roles", Repository, @"D:\Repos\Backlog", Noon) with { SessionId = "local_plan", State = SessionRequestState.Linked };
        AgentSession[] known =
        [
            DesktopSession("transcript-entry", "local_entry"),
            DesktopSession("transcript-plan", "local_plan"),
        ];

        var byEntry = ProjectManagers.QueueApprovalOf([entry], ["transcript-entry"], known: known);
        var byPlan = ProjectManagers.QueueApprovalOf([plan], ["child-1"], ["+orchestrator-pm-roles"], Noon.AddMinutes(10), session => session == "transcript-plan", known);

        Assert.Equal(entry.Id, byEntry?.RequestId);
        Assert.Equal(plan.Id, byPlan?.RequestId);
        Assert.Null(ProjectManagers.QueueApprovalOf([entry], ["transcript-entry"]));
    }

    private static AgentSession DesktopSession(string id, string desktopId) =>
        new(id, AgentSessionKind.Claude, "machine", "PC", id, @"D:\work", null, null, Noon, Noon, AgentSessionState.Running, null, AgentSessionOrigin.Local)
        {
            DesktopSessionId = desktopId,
        };

    private Task CheckInAsync(string repository) => _loops.CheckInAsync(ProjectManager(repository), Ct);

    private LoopCheckIn ProjectManager(string repository) =>
        new("pm-1", LoopKind.ProjectManager, LoopActivity.Listening, (int)Tick.TotalMinutes, LoopHeldWork.None, _clock.GetUtcNow()) { Repository = repository };

    // Differs from QuestionRelayTests' presence: settable at construction.
    private sealed class AwayPresence : IPresence
    {
        public bool IsAway { get; set; }

        public DateTimeOffset? LastInputAt => null;

        public DateTimeOffset? LastPromptAt(string sessionId) => null;
    }
}
