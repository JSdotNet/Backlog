using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel;
using JSdotNet.Results;

using Microsoft.Extensions.Time.Testing;

using ModelContextProtocol;

namespace Backlog.Modules.Notifications.Adapters.UnitTests.Mcp;

/// <summary>
/// <c>clear_notifications</c>, the person's request to settle the open notifications older than
/// a cutoff through an agent: an alert is acknowledged through the centre as its own Dismiss is, a
/// question is closed with a reason only when the call includes questions — and never one a live
/// Sessions session still waits on — and the answer names what was settled and what was skipped.
/// </summary>
public sealed class ClearToolsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Noon);
    private readonly FakeOwner _owner = new();
    private readonly FakeQuestionRelay _relay;

    public ClearToolsTests() => _relay = new FakeQuestionRelay(_clock);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private ClearTools Tools() => new(_owner, _owner, _owner, _relay, _clock);

    [Fact]
    public async Task An_alert_older_than_the_cutoff_is_acknowledged_and_a_newer_one_is_untouched()
    {
        var old = _owner.Add(Alert("Build failed", Noon.AddDays(-10)));
        var recent = _owner.Add(Alert("Build passed", Noon.AddDays(-2)));

        var payload = await Tools().ClearNotificationsAsync(olderThanDays: 7, cancellationToken: Cancellation);

        Assert.Equal([old.Id], _owner.Acknowledged);
        Assert.Equal(NotificationState.Open, _owner.StateOf(recent.Id));
        Assert.Equal([old.Id], payload.Settled.Select(settled => settled.Id));
        Assert.Empty(payload.Skipped);
    }

    [Fact]
    public async Task The_cutoff_defaults_to_seven_days()
    {
        var eightDays = _owner.Add(Alert("Eight days", Noon.AddDays(-8)));
        _owner.Add(Alert("Six days", Noon.AddDays(-6)));

        var payload = await Tools().ClearNotificationsAsync(cancellationToken: Cancellation);

        Assert.Equal([eightDays.Id], _owner.Acknowledged);
        Assert.Equal(Noon.AddDays(-7), payload.Cutoff);
    }

    [Fact]
    public async Task A_question_is_skipped_unless_questions_are_included()
    {
        var question = _owner.Add(Question("Merge it?", Noon.AddDays(-10)));

        var payload = await Tools().ClearNotificationsAsync(cancellationToken: Cancellation);

        Assert.Empty(_owner.Closed);
        Assert.Equal(NotificationState.Open, _owner.StateOf(question.Id));
        var skipped = Assert.Single(payload.Skipped);
        Assert.Equal(question.Id, skipped.Id);
        Assert.Equal("question_not_included", skipped.Reason);
    }

    [Fact]
    public async Task An_included_question_is_closed_on_the_person_s_request()
    {
        var question = _owner.Add(Question("Merge it?", Noon.AddDays(-10)));

        var payload = await Tools().ClearNotificationsAsync(includeQuestions: true, cancellationToken: Cancellation);

        Assert.Equal([(question.Id, "Cleared on the person's request")], _owner.Closed);
        Assert.Empty(_owner.Acknowledged);
        var settled = Assert.Single(payload.Settled);
        Assert.Equal("closed", settled.Outcome);
    }

    [Fact]
    public async Task An_included_question_closes_with_the_reason_the_call_gives()
    {
        var question = _owner.Add(Question("Merge it?", Noon.AddDays(-10)));

        await Tools().ClearNotificationsAsync(includeQuestions: true, reason: "Old sprint", cancellationToken: Cancellation);

        Assert.Equal([(question.Id, "Old sprint")], _owner.Closed);
    }

    [Fact]
    public async Task A_question_a_live_session_still_waits_on_is_skipped_even_when_included()
    {
        var waiting = await WaitingQuestionAsync();
        var relayed = _owner.Add(Relayed(waiting, Noon.AddDays(-10)));

        var payload = await Tools().ClearNotificationsAsync(includeQuestions: true, cancellationToken: Cancellation);

        Assert.Empty(_owner.Closed);
        var skipped = Assert.Single(payload.Skipped);
        Assert.Equal(relayed.Id, skipped.Id);
        Assert.Equal("waiting_in_session", skipped.Reason);
    }

    [Fact]
    public async Task A_question_whose_waiting_question_has_ended_is_closed()
    {
        var waiting = await WaitingQuestionAsync();
        await _relay.CloseAsync(waiting.Id, WaitingQuestionCloseReason.SessionEnded, cancellationToken: Cancellation);
        var relayed = _owner.Add(Relayed(waiting, Noon.AddDays(-10)));

        await Tools().ClearNotificationsAsync(includeQuestions: true, cancellationToken: Cancellation);

        Assert.Equal([relayed.Id], _owner.Closed.Select(closed => closed.Id));
    }

    [Fact]
    public async Task A_run_s_personal_validation_question_is_skipped_even_when_included()
    {
        var validation = _owner.Add(Snapshot(
            new NotificationSource(SessionNotificationSubjects.Context, SessionNotificationSubjects.ValidationSourceKey("run-42", @"D:\worktrees\app")),
            new NotificationSubject(SessionNotificationSubjects.Context, SessionNotificationSubjects.Run, "run-42"),
            NotificationKind.Question,
            "Approve the change?",
            new AnswerSpec([new AnswerChoice("approve", "Approve")]),
            Noon.AddDays(-10)));

        var payload = await Tools().ClearNotificationsAsync(includeQuestions: true, cancellationToken: Cancellation);

        Assert.Empty(_owner.Closed);
        var skipped = Assert.Single(payload.Skipped);
        Assert.Equal(validation.Id, skipped.Id);
        Assert.Equal("gate_question", skipped.Reason);
    }

    [Fact]
    public async Task A_factory_run_gate_question_is_skipped_even_when_included()
    {
        var gate = _owner.Add(Snapshot(
            new NotificationSource("factory", "run-42"),
            new NotificationSubject("factory", "run-gate", "run-42/review"),
            NotificationKind.Question,
            "Run waits at review",
            new AnswerSpec([new AnswerChoice("approve", "Approve")]),
            Noon.AddDays(-10)));

        var payload = await Tools().ClearNotificationsAsync(includeQuestions: true, cancellationToken: Cancellation);

        Assert.Empty(_owner.Closed);
        var skipped = Assert.Single(payload.Skipped);
        Assert.Equal(gate.Id, skipped.Id);
        Assert.Equal("gate_question", skipped.Reason);
    }

    [Fact]
    public async Task An_alert_about_a_run_gate_is_still_acknowledged()
    {
        var passed = _owner.Add(Snapshot(
            new NotificationSource("factory", "run-42"),
            new NotificationSubject("factory", "run-gate", "run-42/review"),
            NotificationKind.Alert,
            "Run passed review",
            answerSpec: null,
            Noon.AddDays(-10)));

        await Tools().ClearNotificationsAsync(includeQuestions: true, cancellationToken: Cancellation);

        Assert.Equal([passed.Id], _owner.Acknowledged);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task A_cutoff_under_one_day_is_refused_and_nothing_changes(int days)
    {
        _owner.Add(Alert("Build failed", Noon.AddDays(-10)));

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            Tools().ClearNotificationsAsync(olderThanDays: days, includeQuestions: true, cancellationToken: Cancellation));

        Assert.Contains("notifications.cutoff_invalid", failure.Message, StringComparison.Ordinal);
        Assert.Empty(_owner.Acknowledged);
        Assert.Empty(_owner.Closed);
    }

    [Fact]
    public async Task A_notification_settled_after_the_list_was_read_counts_as_skipped()
    {
        var first = _owner.Add(Alert("First", Noon.AddDays(-12)));
        var raced = _owner.Add(Alert("Raced", Noon.AddDays(-11)));
        _owner.AfterListing = () => _owner.SettleElsewhere(raced.Id);

        var payload = await Tools().ClearNotificationsAsync(cancellationToken: Cancellation);

        Assert.Equal([first.Id], payload.Settled.Select(settled => settled.Id));
        var skipped = Assert.Single(payload.Skipped);
        Assert.Equal(raced.Id, skipped.Id);
        Assert.Equal("already_settled", skipped.Reason);
    }

    [Fact]
    public async Task The_answer_names_each_settled_notification_oldest_first()
    {
        var question = _owner.Add(Question("Merge it?", Noon.AddDays(-20)));
        var alert = _owner.Add(Alert("Build failed", Noon.AddDays(-10)));

        var payload = await Tools().ClearNotificationsAsync(includeQuestions: true, cancellationToken: Cancellation);

        Assert.Equal(
            [
                new ClearedNotificationPayload(question.Id, "question", "Merge it?", Noon.AddDays(-20), "closed"),
                new ClearedNotificationPayload(alert.Id, "alert", "Build failed", Noon.AddDays(-10), "acknowledged"),
            ],
            payload.Settled);
    }

    [Fact]
    public async Task A_second_call_settles_nothing_new()
    {
        _owner.Add(Alert("Build failed", Noon.AddDays(-10)));
        await Tools().ClearNotificationsAsync(cancellationToken: Cancellation);

        var again = await Tools().ClearNotificationsAsync(cancellationToken: Cancellation);

        Assert.Empty(again.Settled);
        Assert.Empty(again.Skipped);
    }

    [Fact]
    public async Task Without_a_centre_or_snapshots_the_tool_refuses_as_not_available()
    {
        var failure = await Assert.ThrowsAsync<McpException>(() =>
            new ClearTools(_owner).ClearNotificationsAsync(cancellationToken: Cancellation));

        Assert.Contains("notifications.not_available", failure.Message, StringComparison.Ordinal);
    }

    private async Task<WaitingQuestion> WaitingQuestionAsync()
    {
        _relay.IsAway = true;
        var asked = await _relay.AskAsync("sess-7", toolUseId: null, [new RelayQuestion("Which name?")], Cancellation);

        return asked.Question!;
    }

    private static NotificationSnapshot Alert(string title, DateTimeOffset createdAt) =>
        Snapshot(
            new NotificationSource("mcp", Guid.NewGuid().ToString("D")),
            subject: null,
            NotificationKind.Alert,
            title,
            answerSpec: null,
            createdAt);

    private static NotificationSnapshot Question(string title, DateTimeOffset createdAt) =>
        Snapshot(
            new NotificationSource("mcp", Guid.NewGuid().ToString("D")),
            new NotificationSubject("mcp", "ask", Guid.NewGuid().ToString("D")),
            NotificationKind.Question,
            title,
            new AnswerSpec([new AnswerChoice("a", "Alpha")]),
            createdAt);

    private static NotificationSnapshot Relayed(WaitingQuestion waiting, DateTimeOffset createdAt) =>
        Snapshot(
            new NotificationSource(SessionNotificationSubjects.Context, waiting.Id.ToString("D")),
            new NotificationSubject(SessionNotificationSubjects.Context, SessionNotificationSubjects.Session, waiting.SessionId),
            NotificationKind.Question,
            "Which name?",
            new AnswerSpec([], Open: new OpenAnswer()),
            createdAt);

    private static NotificationSnapshot Snapshot(
        NotificationSource source,
        NotificationSubject? subject,
        NotificationKind kind,
        string title,
        AnswerSpec? answerSpec,
        DateTimeOffset createdAt) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            source,
            subject,
            kind,
            NotificationSeverity.Info,
            title,
            "summary",
            "body",
            answerSpec,
            DeepLink: null,
            IsPrivate: false,
            createdAt,
            NotificationState.Open,
            SettledAt: null,
            CloseReason: null,
            Answer: null);

    /// <summary>
    /// The owner instance over one in-memory store: its snapshots list the open ones oldest
    /// first, its centre acknowledges an open alert, and its port closes an open notification —
    /// each refusing one already settled, as the module does.
    /// </summary>
    // Differs from RecordingNotifications: closes over the store the centre and snapshots share, refusing one already settled.
    private sealed class FakeOwner : INotificationCentre, INotificationSnapshots, INotifications
    {
        private readonly Dictionary<Guid, NotificationSnapshot> _store = [];

        public event EventHandler<NotificationChanged>? Changed { add { } remove { } }

        public DeviceIdentity ThisDevice { get; } = new(Guid.NewGuid(), "Desk");

        public List<Guid> Acknowledged { get; } = [];

        public List<(Guid Id, string? Reason)> Closed { get; } = [];

        /// <summary>Runs once the open list has been read: what another device does meanwhile.</summary>
        public Action? AfterListing { get; set; }

        public NotificationSnapshot Add(NotificationSnapshot snapshot)
        {
            _store[snapshot.Id] = snapshot;
            return snapshot;
        }

        public NotificationState StateOf(Guid id) => _store[id].State;

        public void SettleElsewhere(Guid id) => _store[id] = _store[id] with { State = NotificationState.Acknowledged };

        public Task<IReadOnlyList<NotificationSnapshot>> ListOpenAsync(CancellationToken cancellationToken = default)
        {
            IReadOnlyList<NotificationSnapshot> open = [.. _store.Values
                .Where(snapshot => snapshot.State == NotificationState.Open)
                .OrderBy(snapshot => snapshot.CreatedAt)];

            AfterListing?.Invoke();
            AfterListing = null;

            return Task.FromResult(open);
        }

        public Task<NotificationSnapshot?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_store.GetValueOrDefault(notificationId));

        public Task<IReadOnlyList<Guid>> ListSettledIdsSinceAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([.. _store.Values.Where(snapshot => snapshot.State != NotificationState.Open && snapshot.SettledAt >= settledSince).Select(snapshot => snapshot.Id)]);

        public Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Settle(notificationId, NotificationState.Acknowledged, () => Acknowledged.Add(notificationId)));

        public Task<Result> CloseAsync(Guid notificationId, string? reason = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(Settle(notificationId, NotificationState.Closed, () => Closed.Add((notificationId, reason))));

        private Result Settle(Guid id, NotificationState to, Action record)
        {
            if (!_store.TryGetValue(id, out var held)) return Result.Failure(NotificationsErrors.NotFound(id));
            if (held.State != NotificationState.Open) return Result.Failure(NotificationsErrors.AlreadySettled(
                held.State,
                to == NotificationState.Acknowledged
                    ? NotificationRuleIds.AcknowledgementSettlesOnlyAnOpenAlert
                    : NotificationRuleIds.StateMovesOnceFromOpen));

            record();
            _store[id] = held with { State = to };
            return Result.Success();
        }

        public Task<IReadOnlyList<NotificationView>> ListAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<NotificationAnswer>> AnswerAsync(
            Guid notificationId,
            IReadOnlyList<string> choiceIds,
            string? text,
            string? note = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<Guid>> PublishAsync(NotificationDraft draft, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<int>> CloseForSubjectAsync(NotificationSubject subject, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<NotificationAnswer?>> GetAnswerAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
