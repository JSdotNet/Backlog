using Backlog.Mobile.UI.Notifications;
using Backlog.Mobile.UI.Outbox;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sync.Adapters;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// Putting notifications away on this phone, through the projection: a question hidden here sends
/// nothing and stays hidden until it is shown again or settles, and Clear all does to each
/// notification it was given what its kind allows.
/// </summary>
/// <remarks>Rules: .devbook/domain/notifications/requirements.md#requirement-a-question-is-hidden-on-the-phone-alone,
/// .devbook/domain/notifications/requirements.md#requirement-clear-all-settles-alerts-and-hides-questions</remarks>
public sealed class NotificationHiddenTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly ScriptedNotificationService _service = new();
    private readonly InMemoryDeviceStore _device = new();
    private readonly InMemoryNotificationViewStore _store = new();
    private readonly RecordingTray _tray = new();
    private readonly CloudSyncClient _sync;
    private readonly DeviceOutbox _outbox;
    private readonly NotificationViewProjection _projection;

    public NotificationHiddenTests()
    {
        _sync = new CloudSyncClient(new HttpClient(new Handler(_service)) { BaseAddress = new Uri("https://sync.test") });
        _outbox = new DeviceOutbox(_device, [new ReplyOutboxKind(_sync)], _clock);
        _projection = Start();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The app starting over what this phone's file holds.</summary>
    private NotificationViewProjection Start() => new(_store, _outbox, _sync, TestDevices.Paired(), _clock, _tray);

    private static NotificationSnapshot Question(string title = "Which rounding rule?") =>
        TestNotifications.Question(title, Now.AddMinutes(-30));

    private static NotificationSnapshot OwnerOnly() =>
        TestNotifications.Question("Which rounding rule?", Now.AddMinutes(-30), TestNotifications.YesNo with { AnswerOn = AnswerOn.Owner });

    private static NotificationSnapshot Alert(string title = "Remark left") => TestNotifications.Alert(title, Now.AddMinutes(-20));

    private async Task PullAsync(DateTimeOffset pushedAt, params NotificationSnapshot[] notifications)
    {
        _service.State = InboxServiceState.Answering;
        foreach (var notification in notifications) _service.Publish(notification, pushedAt);
        await _projection.PullAsync(Token);

        // From here on the replies stay queued, where the test can read them.
        _service.State = InboxServiceState.Unreachable;
    }

    private PhoneNotification Held(NotificationSnapshot notification) => _projection.Find(notification.Id)!;

    private NotificationClearing Everything() => NotificationClearing.Of(_projection.Notifications());

    [Fact]
    public async Task Hiding_a_question_only_its_owner_answers()
    {
        var question = OwnerOnly();
        await PullAsync(Now.AddMinutes(-1), question);

        Assert.True(await _projection.HideAsync(question.Id, Token));

        Assert.True(Held(question).IsHidden);
        Assert.Equal(0, NotificationFilters.CountWaiting(_projection.Notifications(), NotificationFilter.None));
        Assert.Empty(_outbox.Entries);
        Assert.True(_projection.HoldsAny);
    }

    [Fact]
    public async Task The_owner_pushes_a_hidden_question_again()
    {
        var question = Question();
        await PullAsync(Now.AddMinutes(-10), question);
        await _projection.HideAsync(question.Id, Token);

        await PullAsync(Now.AddMinutes(-1), question);

        Assert.Equal(Now.AddMinutes(-1), Held(question).StampedAt);
        Assert.True(Held(question).IsHidden);
    }

    [Fact]
    public async Task The_app_restarts_with_a_question_hidden()
    {
        var question = Question();
        await PullAsync(Now.AddMinutes(-1), question);
        await _projection.HideAsync(question.Id, Token);

        using var restarted = Start();

        Assert.True(restarted.Find(question.Id)!.IsHidden);
    }

    [Fact]
    public async Task The_owner_settles_a_hidden_question()
    {
        var question = Question();
        await PullAsync(Now.AddMinutes(-10), question);
        await _projection.HideAsync(question.Id, Token);

        await PullAsync(Now.AddMinutes(-1), TestNotifications.Answered(question, Guid.NewGuid(), Guid.NewGuid(), Now.AddMinutes(-1), "yes"));

        Assert.Equal((false, NotificationStanding.AnsweredElsewhere), (Held(question).IsHidden, Held(question).Standing));
    }

    [Fact]
    public async Task Hiding_a_question_the_tray_shows()
    {
        var question = Question();
        await PullAsync(Now.AddMinutes(-1), question);

        await _projection.HideAsync(question.Id, Token);

        Assert.Equal([question.Id], _tray.Cancelled);
    }

    [Fact]
    public async Task An_alert_is_never_hidden()
    {
        var alert = Alert();
        await PullAsync(Now.AddMinutes(-1), alert);

        Assert.False(await _projection.HideAsync(alert.Id, Token));

        Assert.True(Held(alert).CanDismiss);
        Assert.Empty(_store.ReadHidden());
        Assert.Empty(_tray.Cancelled);
    }

    [Fact]
    public async Task Showing_a_hidden_question_again_makes_it_wait_and_leaves_the_others_hidden()
    {
        var (shown, stays) = (Question(), Question("Which release note?"));
        await PullAsync(Now.AddMinutes(-1), shown, stays);
        await _projection.HideAsync(shown.Id, Token);
        await _projection.HideAsync(stays.Id, Token);

        await _projection.ShowAgainAsync([shown.Id], Token);

        Assert.True(Held(shown).CanAnswer);
        Assert.True(Held(stays).IsHidden);
        Assert.Equal([stays.Id], _store.ReadHidden());
    }

    [Fact]
    public async Task Confirming_clear_all()
    {
        var (first, second, question, ownerOnly, stale) = (Alert("First"), Alert("Second"), Question(), OwnerOnly(), Question("Abandoned"));
        await PullAsync(Now.AddDays(-15), stale);
        await PullAsync(Now.AddMinutes(-1), first, second, question, ownerOnly);

        await _projection.ClearAsync(Everything(), Token);

        var replies = _outbox.Entries.Select(ReplyOutboxKind.Read).ToList();
        Assert.Equal(new HashSet<Guid> { first.Id, second.Id }, replies.Select(reply => reply.NotificationId).ToHashSet());
        Assert.Equal(2, replies.Count);
        Assert.All(replies, reply => Assert.Equal((0, null, null), (reply.ChoiceIds.Count, reply.Text, reply.Note)));
        Assert.True(Held(question).IsHidden);
        Assert.True(Held(ownerOnly).IsHidden);
        Assert.Null(_projection.Find(stale.Id));
        Assert.Equal(new HashSet<Guid> { question.Id, ownerOnly.Id }, _tray.Cancelled.ToHashSet());
        Assert.Equal(0, Everything().Total);
    }

    [Fact]
    public async Task A_stale_card_cleared_comes_back_on_its_owners_next_push()
    {
        var stale = Question("Abandoned");
        await PullAsync(Now.AddDays(-15), stale);
        await _projection.ClearAsync(Everything(), Token);

        await PullAsync(Now.AddMinutes(-1), stale);

        Assert.True(Held(stale).CanAnswer);
    }

    [Fact]
    public async Task Clearing_leaves_what_it_was_not_given()
    {
        var (alert, question) = (Alert(), Question());
        await PullAsync(Now.AddMinutes(-2), alert, question);
        var counted = Everything();
        var (lateAlert, lateQuestion) = (Alert("Late alert"), Question("Late question"));
        await PullAsync(Now.AddMinutes(-1), lateAlert, lateQuestion);

        await _projection.ClearAsync(counted, Token);

        Assert.True(Held(lateAlert).CanDismiss);
        Assert.True(Held(lateQuestion).CanAnswer);
        Assert.Equal(alert.Id, ReplyOutboxKind.Read(Assert.Single(_outbox.Entries)).NotificationId);
    }

    [Fact]
    public async Task Clearing_many_tells_the_screens_only_once_everything_is_cleared()
    {
        await PullAsync(Now.AddMinutes(-1), Alert("A"), Alert("B"), Alert("C"), Question("D"), Question("E"));

        // What was left to clear each time the screens were told. The outbox's own flush may
        // tell them again afterwards, off this thread.
        var left = new System.Collections.Concurrent.ConcurrentQueue<int>();
        _projection.Changed += () => left.Enqueue(Everything().Total);

        await _projection.ClearAsync(Everything(), Token);

        Assert.NotEmpty(left);
        Assert.All(left, total => Assert.Equal(0, total));
    }

    [Fact]
    public async Task Clearing_again_after_the_phone_ran_out_of_room_queues_no_alert_twice()
    {
        var (first, second, question) = (Alert("First"), Alert("Second"), Question());
        await PullAsync(Now.AddMinutes(-1), first, second, question);
        _device.RoomFor = 1;

        await Assert.ThrowsAsync<IOException>(() => _projection.ClearAsync(Everything(), Token));
        Assert.Single(_outbox.Entries);
        Assert.Single(Everything().Alerts);

        _device.RoomFor = null;
        await _projection.ClearAsync(Everything(), Token);

        Assert.Equal(
            new[] { first.Id, second.Id }.Order(),
            _outbox.Entries.Select(entry => ReplyOutboxKind.Read(entry).NotificationId).Order());
        Assert.True(Held(question).IsHidden);
    }

    [Fact]
    public async Task An_answer_the_phone_could_not_queue_waits_again_also_after_a_restart()
    {
        var question = Question();
        await PullAsync(Now.AddMinutes(-1), question);
        _device.RoomFor = 0;

        await Assert.ThrowsAsync<IOException>(() => _projection.ReplyAsync(question.Id, ["yes"], text: null, cancellationToken: Token));

        Assert.True(Held(question).CanAnswer);
        using var restarted = Start();
        Assert.True(restarted.Find(question.Id)!.CanAnswer);
    }

    [Fact]
    public async Task A_dismissal_the_phone_could_not_queue_waits_again_also_after_a_restart()
    {
        var alert = Alert();
        await PullAsync(Now.AddMinutes(-1), alert);
        _device.RoomFor = 0;

        await Assert.ThrowsAsync<IOException>(() => _projection.AcknowledgeAsync(alert.Id, Token));

        Assert.True(Held(alert).CanDismiss);
        using var restarted = Start();
        Assert.True(restarted.Find(alert.Id)!.CanDismiss);
    }

    [Fact]
    public async Task An_alert_a_clear_could_not_queue_waits_again_after_a_restart()
    {
        var (first, second) = (Alert("First"), Alert("Second"));
        await PullAsync(Now.AddMinutes(-1), first, second);
        _device.RoomFor = 1;

        await Assert.ThrowsAsync<IOException>(() => _projection.ClearAsync(Everything(), Token));

        using var restarted = Start();
        Assert.Single(NotificationClearing.Of(restarted.Notifications()).Alerts);
    }

    [Fact]
    public async Task A_reply_the_phone_can_neither_queue_nor_forget_reports_why_it_was_not_queued()
    {
        var alert = Alert();
        await PullAsync(Now.AddMinutes(-1), alert);
        _device.RoomFor = 0;
        _store.RefuseRemoveSent = true;

        await Assert.ThrowsAsync<IOException>(() => _projection.AcknowledgeAsync(alert.Id, Token));

        Assert.True(Held(alert).CanDismiss);
    }

    [Fact]
    public async Task A_hide_the_phone_cannot_keep_leaves_the_question_waiting()
    {
        var question = Question();
        await PullAsync(Now.AddMinutes(-1), question);
        _store.RefuseHidden = true;

        await Assert.ThrowsAsync<IOException>(() => _projection.HideAsync(question.Id, Token));

        Assert.True(Held(question).CanAnswer);
        Assert.Empty(_tray.Cancelled);
    }

    public void Dispose()
    {
        _projection.Dispose();
        _outbox.Dispose();
    }

    private sealed class Handler(ScriptedNotificationService service) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            service.AnswerAsync(request, cancellationToken);
    }
}

/// <summary>A phone's tray that remembers which entries were taken out of it.</summary>
internal sealed class RecordingTray : INotificationTray
{
    private readonly List<Guid> _cancelled = [];

    public IReadOnlyList<Guid> Cancelled => _cancelled;

    public void Cancel(Guid notificationId) => _cancelled.Add(notificationId);
}
