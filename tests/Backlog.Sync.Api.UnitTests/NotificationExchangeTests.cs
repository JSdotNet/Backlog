using Backlog.SharedKernel.Handlers;
using System.Net.Http.Json;

using Backlog.Modules.Notifications;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Storage;
using Backlog.Modules.Notifications.Sync;
using Backlog.Modules.Notifications.Extensions;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.Adapters.Notifications;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.DataTransferObjects.Notifications;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Sync.Api.UnitTests;

/// <summary>
/// The owner desktop's notification exchange end to end (local ADR 0039,
/// <c>.devbook/domain/notifications/requirements.md#answering-from-another-device</c>): the
/// real Notifications module over its own <c>backlog.db</c>, the real
/// <see cref="NotificationSyncSession"/> and a real sync service, with a phone and a second
/// desktop of the same owner replying through the API. What it proves is the owner's half —
/// the first valid reply wins, every other one is rejected with its reason and the viewers can
/// read that reason off the feed, and every processed reply is deleted.
/// </summary>
public sealed class NotificationExchangeTests : IDisposable
{
    private static readonly Guid DesktopInstance = Guid.Parse("7f3a0000-0000-0000-0000-0000000000d1");

    private readonly SyncServiceFactory _service = new();
    private readonly TemporaryDirectory _temp = new("notification-sync");
    private ServiceProvider? _desktop;
    private ServiceProvider? _secondDesktop;
    private Guid _ownerId;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _desktop?.Dispose();
        _secondDesktop?.Dispose();
        _service.Dispose();
        TestDatabases.Release(_temp.Path);
        _temp.Dispose();
    }

    [Fact]
    public async Task A_question_published_on_the_desktop_reaches_the_phone()
    {
        var owner = await OwnerWithViewersAsync();
        var id = await owner.AskAsync();

        var synced = Assert.IsType<Ok<NotificationSyncSummary>>((await owner.Session.SyncAsync(Cancellation)).Value).Value;

        Assert.Equal(1, synced.Pushed);

        var arrived = Assert.Single((await owner.Phone.PullNotifications()).Notifications);
        var payload = NotificationPayloads.Read(arrived.Change);
        Assert.NotNull(payload);
        Assert.Equal(id, payload.Notification.Id);
        Assert.Equal(NotificationState.Open, payload.Notification.State);
        Assert.Equal("Run the migration against staging?", payload.Notification.Title);
        Assert.Equal(["yes", "no"], payload.Notification.AnswerSpec!.Choices.Select(choice => choice.Id));
    }

    /// <summary>Local ADR 0039 §7 end to end: the owner uploads the run's screenshot, the
    /// service takes the notification that names it, and the phone finds it listed, referenced
    /// ahead of the handoff, and fetches the very bytes.</summary>
    [Fact]
    public async Task A_questions_screenshot_reaches_the_phone_byte_for_byte()
    {
        var owner = await OwnerWithViewersAsync();
        var bytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };
        var path = _temp.Combine("board.png");
        await File.WriteAllBytesAsync(path, bytes, Cancellation);

        var published = Assert.IsType<Ok<Guid>>((await owner.Notifications.PublishAsync(
            new NotificationDraft(
                new NotificationSource("sessions", "run-58"),
                new NotificationSubject("sessions", "session", "run-58"),
                NotificationKind.Question,
                NotificationSeverity.Warning,
                "Approve the validation of run-58?",
                "Personal Validation",
                "## Handoff",
                new AnswerSpec([new AnswerChoice("approve", "Approve"), new AnswerChoice("revise", "Revise")]),
                Images: [new NotificationImage("board.png", "image/png", bytes.Length, path)]),
            Cancellation)).Value).Value;

        await owner.Session.SyncAsync(Cancellation);

        var arrived = Assert.Single((await owner.Phone.PullNotifications()).Notifications).Change;
        Assert.Equal(published, arrived.Id);
        var listed = Assert.Single(arrived.Attachments!);
        Assert.StartsWith(
            $"![board.png](backlog-attachment:{listed.Id:D})",
            NotificationPayloads.Read(arrived)!.Notification.BodyMarkdown,
            StringComparison.Ordinal);

        var fetched = await owner.Phone.GetByteArrayAsync(SyncRoutes.AttachmentFor(listed.Id), Cancellation);
        Assert.Equal(bytes, fetched);
    }

    /// <summary>Local ADR 0039 §6: the repository the owner worked out rides on the document,
    /// and the sync service, which reads none of it, hands it to the phone as it was written.</summary>
    [Fact]
    public async Task The_repository_the_owner_published_reaches_the_phone_untouched()
    {
        var owner = await OwnerWithViewersAsync(new EveryNotificationAbout("Backlog"));
        var id = await owner.AskAsync();

        Assert.IsType<Ok<NotificationSyncSummary>>((await owner.Session.SyncAsync(Cancellation)).Value);

        var arrived = Assert.Single((await owner.Phone.PullNotifications()).Notifications);
        var payload = NotificationPayloads.Read(arrived.Change);
        Assert.Equal(id, payload!.Notification.Id);
        Assert.Equal("Backlog", payload.Repository!.Alias);
    }

    private sealed class EveryNotificationAbout(string alias) : INotificationRepositorySource
    {
        public Task<IReadOnlyDictionary<Guid, string?>> ResolveAsync(IReadOnlyList<NotificationSnapshot> notifications, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, string?>>(notifications.ToDictionary(n => n.Id, _ => (string?)alias));
    }

    /// <summary>
    /// <c>requirements.md</c> — "Two replies race": the phone replies Yes and the second desktop
    /// No, and the owner processes the phone's first. The answer is Yes, the laptop's reply is
    /// rejected as already answered, both are deleted, and the feed tells both viewers.
    /// </summary>
    [Fact]
    public async Task Two_replies_racing_settle_on_the_first_and_the_second_is_rejected_as_already_answered()
    {
        var owner = await OwnerWithViewersAsync();
        var id = await owner.AskAsync();
        await owner.Session.SyncAsync(Cancellation);

        var fromPhone = await owner.ReplyAsync(owner.Phone, id, "yes");
        var fromLaptop = await owner.ReplyAsync(owner.Laptop, id, "no");

        var synced = Assert.IsType<Ok<NotificationSyncSummary>>((await owner.Session.SyncAsync(Cancellation)).Value).Value;

        Assert.True(synced.PolledReplies);
        Assert.Equal(1, synced.Accepted);
        Assert.Equal(1, synced.Rejected);

        var answer = Assert.IsType<Ok<NotificationAnswer?>>((await owner.Notifications.GetAnswerAsync(id, Cancellation)).Value).Value;
        Assert.NotNull(answer);
        Assert.Equal(fromPhone.Id, answer.ReplyId);
        Assert.Equal(["yes"], answer.ChoiceIds);
        Assert.Equal(owner.PhoneDevice, answer.FromDeviceId);

        var payload = await owner.LatestOnTheFeedAsync(id);
        Assert.Equal(NotificationState.Answered, payload.Notification.State);
        Assert.Equal(fromPhone.Id, payload.Notification.Answer!.ReplyId);
        var rejected = Assert.Single(payload.RejectedReplies);
        Assert.Equal(fromLaptop.Id, rejected.ReplyId);
        Assert.Equal(NotificationReplyReasons.AlreadyAnswered, rejected.Reason);
        Assert.Equal(owner.LaptopDevice, rejected.FromDeviceId);

        Assert.Empty((await owner.Desktop.ListReplies(DesktopInstance)).Replies);
    }

    [Fact]
    public async Task A_reply_after_the_publisher_closed_the_question_is_rejected_as_closed()
    {
        var owner = await OwnerWithViewersAsync();
        var id = await owner.AskAsync();
        await owner.Session.SyncAsync(Cancellation);

        Assert.IsType<Ok>((await owner.Notifications.CloseAsync(id, "Session archived", Cancellation)).Value);
        await owner.ReplyAsync(owner.Phone, id, "yes");

        // A second open question keeps the reply poll running.
        await owner.AskAsync();
        var synced = Assert.IsType<Ok<NotificationSyncSummary>>((await owner.Session.SyncAsync(Cancellation)).Value).Value;

        Assert.Equal(0, synced.Accepted);
        Assert.Equal(1, synced.Rejected);

        var payload = await owner.LatestOnTheFeedAsync(id);
        Assert.Equal(NotificationState.Closed, payload.Notification.State);
        Assert.Equal(NotificationReplyReasons.Closed, Assert.Single(payload.RejectedReplies).Reason);
        Assert.Empty((await owner.Desktop.ListReplies(DesktopInstance)).Replies);
    }

    /// <summary><c>requirements.md</c> — "An invalid reply can be sent again".</summary>
    [Fact]
    public async Task A_reply_that_does_not_fit_is_rejected_as_invalid_and_the_viewer_can_reply_again()
    {
        var owner = await OwnerWithViewersAsync();
        var id = await owner.AskAsync();
        await owner.Session.SyncAsync(Cancellation);

        var wrong = await owner.ReplyAsync(owner.Phone, id, "maybe");
        await owner.Session.SyncAsync(Cancellation);

        var payload = await owner.LatestOnTheFeedAsync(id);
        Assert.Equal(NotificationState.Open, payload.Notification.State);
        var rejected = Assert.Single(payload.RejectedReplies);
        Assert.Equal(wrong.Id, rejected.ReplyId);
        Assert.Equal(NotificationReplyReasons.Invalid, rejected.Reason);
        Assert.Equal("reply.invalid", rejected.Code);

        var right = await owner.ReplyAsync(owner.Phone, id, "no");
        var synced = Assert.IsType<Ok<NotificationSyncSummary>>((await owner.Session.SyncAsync(Cancellation)).Value).Value;

        Assert.Equal(1, synced.Accepted);
        Assert.Equal(right.Id, Assert.IsType<Ok<NotificationAnswer?>>((await owner.Notifications.GetAnswerAsync(id, Cancellation)).Value).Value!.ReplyId);
    }

    [Fact]
    public async Task An_owner_only_question_rejects_the_phones_reply_as_invalid()
    {
        var owner = await OwnerWithViewersAsync();
        var id = await owner.AskAsync(AnswerOn.Owner);
        await owner.Session.SyncAsync(Cancellation);

        await owner.ReplyAsync(owner.Phone, id, "yes");
        await owner.Session.SyncAsync(Cancellation);

        var payload = await owner.LatestOnTheFeedAsync(id);
        Assert.Equal(NotificationState.Open, payload.Notification.State);
        var rejected = Assert.Single(payload.RejectedReplies);
        Assert.Equal(NotificationReplyReasons.Invalid, rejected.Reason);
        Assert.Equal("reply.owner_only", rejected.Code);
    }

    [Fact]
    public async Task A_question_answered_on_the_desktop_itself_travels_as_answered()
    {
        var owner = await OwnerWithViewersAsync();
        var id = await owner.AskAsync();
        await owner.Session.SyncAsync(Cancellation);

        var local = await owner.Replies.AcceptReplyAsync(
            new NotificationReply(Guid.CreateVersion7(), id, DesktopInstance, DesktopInstance, ["no"], null, DateTimeOffset.UtcNow),
            Cancellation);
        Assert.IsType<Ok<NotificationAnswer>>(local.Value);

        var synced = Assert.IsType<Ok<NotificationSyncSummary>>((await owner.Session.SyncAsync(Cancellation)).Value).Value;

        Assert.Equal(1, synced.Pushed);

        // The cycle that settles the last question lists the replies once more.
        Assert.True(synced.PolledReplies);
        Assert.Equal(NotificationState.Answered, (await owner.LatestOnTheFeedAsync(id)).Notification.State);
    }

    /// <summary>An alert open alone keeps the reply poll running, since a viewer acknowledges it
    /// with a reply (local ADR 0039 §2); it is still pushed once.</summary>
    [Fact]
    public async Task With_only_an_alert_open_the_exchange_asks_for_replies()
    {
        var owner = await OwnerWithViewersAsync();
        await owner.AlertAsync();

        var first = Assert.IsType<Ok<NotificationSyncSummary>>((await owner.Session.SyncAsync(Cancellation)).Value).Value;
        var second = Assert.IsType<Ok<NotificationSyncSummary>>((await owner.Session.SyncAsync(Cancellation)).Value).Value;

        Assert.Equal(1, first.Pushed);
        Assert.True(first.PolledReplies);
        Assert.Equal(0, second.Pushed);
        Assert.True(second.PolledReplies);
    }

    /// <summary>
    /// <c>requirements.md</c> — "A viewer acknowledges an alert through its owner", scenario
    /// "Dismissing an alert on the phone": the phone's acknowledgement — a reply with no choice,
    /// text or note — goes through the replies route, the owner takes it, and the feed every
    /// device reads carries the alert as Acknowledged on the phone.
    /// </summary>
    [Fact]
    public async Task An_acknowledgement_from_the_phone_settles_the_alert_on_every_device()
    {
        var owner = await OwnerWithViewersAsync();
        var id = await owner.AlertAsync();
        await owner.Session.SyncAsync(Cancellation);

        await owner.ReplyAsync(owner.Phone, id);
        var synced = Assert.IsType<Ok<NotificationSyncSummary>>((await owner.Session.SyncAsync(Cancellation)).Value).Value;

        Assert.Equal(1, synced.Accepted);
        var payload = await owner.LatestOnTheFeedAsync(id);
        Assert.Equal(NotificationState.Acknowledged, payload.Notification.State);
        Assert.Equal(owner.PhoneDevice, payload.Notification.AcknowledgedFromDeviceId);
        Assert.Empty(payload.RejectedReplies);
        Assert.Empty((await owner.Desktop.ListReplies(DesktopInstance)).Replies);
    }

    /// <summary>Scenario "Dismissed on two devices": the phone and the laptop both acknowledge;
    /// the owner takes the first, the second changes nothing and is no rejection.</summary>
    [Fact]
    public async Task Dismissed_on_two_devices_the_owner_takes_the_first_and_ignores_the_second()
    {
        var owner = await OwnerWithViewersAsync();
        var id = await owner.AlertAsync();
        await owner.Session.SyncAsync(Cancellation);

        await owner.ReplyAsync(owner.Phone, id);
        await owner.ReplyAsync(owner.Laptop, id);
        await owner.Session.SyncAsync(Cancellation);

        var payload = await owner.LatestOnTheFeedAsync(id);
        Assert.Equal(NotificationState.Acknowledged, payload.Notification.State);
        Assert.Equal(owner.PhoneDevice, payload.Notification.AcknowledgedFromDeviceId);
        Assert.Empty(payload.RejectedReplies);
        Assert.Empty((await owner.Desktop.ListReplies(DesktopInstance)).Replies);
    }

    /// <summary>Scenario "The alert closed first": the publisher closed it before the phone's
    /// acknowledgement arrived, so the owner rejects it as closed and every device reads Closed.</summary>
    [Fact]
    public async Task The_alert_closed_first_rejects_the_acknowledgement_as_closed()
    {
        var owner = await OwnerWithViewersAsync();
        var id = await owner.AlertAsync();
        await owner.Session.SyncAsync(Cancellation);

        Assert.IsType<Ok>((await owner.Notifications.CloseAsync(id, "Run finished", Cancellation)).Value);
        var acknowledgement = await owner.ReplyAsync(owner.Phone, id);
        var synced = Assert.IsType<Ok<NotificationSyncSummary>>((await owner.Session.SyncAsync(Cancellation)).Value).Value;

        Assert.Equal(1, synced.Rejected);
        var payload = await owner.LatestOnTheFeedAsync(id);
        Assert.Equal(NotificationState.Closed, payload.Notification.State);
        var rejected = Assert.Single(payload.RejectedReplies);
        Assert.Equal(acknowledgement.Id, rejected.ReplyId);
        Assert.Equal(NotificationReplyReasons.Closed, rejected.Reason);
    }

    /// <summary><c>requirements.md</c> — "An alert's actions stay on its owner", scenario "A
    /// schedule alert on the phone": the owner's schedule alert offers Open run and Open
    /// Schedules, and what reaches the phone carries neither — only the alert, to dismiss.</summary>
    [Fact]
    public async Task A_schedule_alerts_actions_stay_on_the_owner_and_never_reach_the_phone()
    {
        var owner = await OwnerWithViewersAsync();
        var id = Assert.IsType<Ok<Guid>>((await owner.Notifications.PublishAsync(
            new NotificationDraft(
                new NotificationSource("sessions", "schedule-manager-offline"),
                Subject: null,
                NotificationKind.Alert,
                NotificationSeverity.Warning,
                "The Schedules Manager is offline",
                "Two schedules are waiting.",
                string.Empty,
                Actions:
                [
                    new NotificationAction("Open run", "backlog://window/sessions?session=run-1"),
                    new NotificationAction("Open Schedules", "backlog://window/schedules"),
                ]),
            Cancellation)).Value).Value;

        await owner.Session.SyncAsync(Cancellation);

        var arrived = Assert.Single((await owner.Phone.PullNotifications()).Notifications).Change;
        Assert.Equal(id, arrived.Id);
        Assert.DoesNotContain("backlog://window", arrived.Notification.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(NotificationKind.Alert, NotificationPayloads.Read(arrived)!.Notification.Kind);
    }

    /// <summary>
    /// A source that names its notification by a derived id — one spec-manager question read on
    /// two signed-in desktops — publishes the same id on both. The replica keeps the desktop that
    /// put it there first, and the second closes its own copy rather than ask the person a
    /// question whose answer its owner would never see.
    /// </summary>
    [Fact]
    public async Task A_notification_another_desktop_put_on_the_replica_first_closes_on_the_second()
    {
        var owner = await OwnerWithViewersAsync();
        var shared = Guid.Parse("5a5a0000-0000-5000-8000-000000000001");
        var draft = new NotificationDraft(
            new NotificationSource("spec-manager", "billing/q-1"),
            new NotificationSubject("spec-manager", "question", "q-1"),
            NotificationKind.Question,
            NotificationSeverity.Info,
            "Which rounding rule applies?",
            "#7 Rounding",
            string.Empty,
            new AnswerSpec([new AnswerChoice("1", "Half even"), new AnswerChoice("2", "Half up")]),
            Id: shared);
        await owner.Notifications.PublishAsync(draft, Cancellation);
        Assert.IsType<Ok<NotificationSyncSummary>>((await owner.Session.SyncAsync(Cancellation)).Value);

        var (second, notifications) = SecondDesktop(owner);
        await notifications.PublishAsync(draft, Cancellation);
        Assert.IsType<Ok<NotificationSyncSummary>>((await second.SyncAsync(Cancellation)).Value);

        var status = await new NotificationUseCases(_secondDesktop!).GetAsync(shared, Cancellation);
        Assert.Equal(NotificationState.Closed, status!.State);
        Assert.Equal(NotificationReplication.OwnedElsewhereReason, status.CloseReason);

        var onTheFeed = await owner.LatestOnTheFeedAsync(shared);
        Assert.Equal(DesktopInstance, onTheFeed.Notification.OwnerInstanceId);
        Assert.Equal(NotificationState.Open, onTheFeed.Notification.State);

        // Closed and marked pushed, so the next exchange offers nothing of it again.
        Assert.Equal(0, Assert.IsType<Ok<NotificationSyncSummary>>((await second.SyncAsync(Cancellation)).Value).Value.Pushed);
    }

    /// <summary>The laptop as a second desktop of the same owner: its own instance, its own
    /// notifications, its own exchange.</summary>
    private (NotificationSyncSession Session, NotificationUseCases Notifications) SecondDesktop(Owner owner)
    {
        var root = _temp.Combine("laptop");
        Directory.CreateDirectory(root);
        var identity = new StubDeviceIdentity(new DeviceIdentity(Guid.Parse("7f3a0000-0000-0000-0000-0000000000d2"), "LAPTOP"));

        var services = new ServiceCollection();
        services.AddSingleton<IDeviceIdentitySource>(identity);
        services.AddSingleton<INotificationRepository>(new SqliteNotificationRepository(root));
        services.AddNotificationsModule();
        _secondDesktop = services.BuildServiceProvider();

        var notifications = new NotificationUseCases(_secondDesktop);
        var session = new NotificationSyncSession(
            new NotificationSyncClient(owner.Laptop),
            new NotificationReplication(Exchange(_secondDesktop, close: true)),
            new FileNotificationSyncStateStore(Path.Combine(root, "notification-sync-state.json")),
            new InMemoryDeviceCredentialStore(new DeviceCredential(_ownerId, owner.LaptopDevice, "Laptop", "unused")),
            identity,
            TimeProvider.System);

        return (session, notifications);
    }

    // --- The owner and its viewers ------------------------------------------------------

    /// <summary>The exchange's use cases as the host registers them, with the close of one owned elsewhere
    /// only where the test composed it.</summary>
    private static NotificationExchangeHandlers Exchange(IServiceProvider desktop, bool close) => new(
        desktop.GetRequiredService<IQueryHandler<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>>>(),
        desktop.GetRequiredService<IQueryHandler<GetNotificationSnapshot.Query, NotificationSnapshot?>>(),
        desktop.GetRequiredService<IQueryHandler<ListSettledNotificationIds.Query, IReadOnlyList<Guid>>>(),
        desktop.GetRequiredService<ICommandHandler<AcceptNotificationReply.Command, Result<NotificationAnswer>>>(),
        desktop.GetRequiredService<ICommandHandler<AcknowledgeNotificationReply.Command, Result>>(),
        close ? desktop.GetRequiredService<ICommandHandler<CloseNotification.Command, Result>>() : null);

    private async Task<Owner> OwnerWithViewersAsync(INotificationRepositorySource? repositories = null)
    {
        var desktopHttp = _service.CreateClient();
        var registration = await desktopHttp.RegisterDevice("Study desktop");
        desktopHttp.Bearing(await desktopHttp.DeviceToken(registration));
        _ownerId = registration.OwnerId;

        var (phone, phoneDevice) = await PairAsync(desktopHttp, "Phone");
        var (laptop, laptopDevice) = await PairAsync(desktopHttp, "Laptop");

        var identity = new StubDeviceIdentity(new DeviceIdentity(DesktopInstance, "STUDY-DESKTOP"));

        var services = new ServiceCollection();
        services.AddSingleton<IDeviceIdentitySource>(identity);
        services.AddSingleton<INotificationRepository>(new SqliteNotificationRepository(_temp.Path));
        services.AddNotificationsModule();
        _desktop = services.BuildServiceProvider();

        var session = new NotificationSyncSession(
            new NotificationSyncClient(desktopHttp),
            new NotificationReplication(Exchange(_desktop, close: false), repositories),
            new FileNotificationSyncStateStore(_temp.Combine("notification-sync-state.json")),
            new InMemoryDeviceCredentialStore(new DeviceCredential(registration.OwnerId, registration.DeviceId, "Study desktop", registration.Credential!)),
            identity,
            TimeProvider.System);

        return new Owner(
            desktopHttp,
            phone,
            phoneDevice,
            laptop,
            laptopDevice,
            session,
            new NotificationUseCases(_desktop),
            new NotificationUseCases(_desktop));
    }

    private async Task<(HttpClient Client, Guid DeviceId)> PairAsync(HttpClient owner, string name)
    {
        var code = await owner.MintPairingCode();
        var client = _service.CreateClient();
        var paired = await client.PostAsJsonAsync(
            SyncRoutes.Absolute(SyncRoutes.RedeemPairingCode),
            new RedeemPairingCodeRequest(code.Code, name),
            Cancellation);
        var registration = (await paired.Content.ReadFromJsonAsync<DeviceRegistrationResponse>(Cancellation))!;
        client.Bearing(await client.DeviceToken(registration));

        return (client, registration.DeviceId);
    }

    private sealed record Owner(
        HttpClient Desktop,
        HttpClient Phone,
        Guid PhoneDevice,
        HttpClient Laptop,
        Guid LaptopDevice,
        NotificationSyncSession Session,
        NotificationUseCases Notifications,
        NotificationUseCases Replies)
    {
        public async Task<Guid> AskAsync(AnswerOn answerOn = AnswerOn.AnyInstance)
        {
            var published = Assert.IsType<Ok<Guid>>((await Notifications.PublishAsync(
                new NotificationDraft(
                    new NotificationSource("mcp", "ask-17"),
                    new NotificationSubject("sessions", "session", "sess-91"),
                    NotificationKind.Question,
                    NotificationSeverity.Warning,
                    "Run the migration against staging?",
                    "0042_add_device_kind",
                    "3 tables changed",
                    new AnswerSpec([new AnswerChoice("yes", "Yes, run it"), new AnswerChoice("no", "Not now")], AnswerOn: answerOn)),
                Cancellation)).Value).Value;

            return published;
        }

        public async Task<Guid> AlertAsync() =>
            Assert.IsType<Ok<Guid>>((await Notifications.PublishAsync(
                new NotificationDraft(
                    new NotificationSource("devbook", "remark-1"),
                    Subject: null,
                    NotificationKind.Alert,
                    NotificationSeverity.Info,
                    "Remark left on Storage and sync",
                    "Does the reply container need its own TTL?",
                    string.Empty),
                Cancellation)).Value).Value;

        public async Task<NotificationReplyPost> ReplyAsync(HttpClient viewer, Guid notificationId, params string[] choiceIds)
        {
            var reply = new NotificationReplyPost(Guid.CreateVersion7(), notificationId, DesktopInstance, choiceIds, null, DateTimeOffset.UtcNow);
            var posted = await viewer.PostReply(reply);
            posted.EnsureSuccessStatusCode();
            return reply;
        }

        /// <summary>The last version of one notification the feed holds, as a viewer reads it.</summary>
        public async Task<NotificationPayload<NotificationSnapshot>> LatestOnTheFeedAsync(Guid id)
        {
            var feed = await Phone.PullNotifications();
            var latest = feed.Notifications.Last(record => record.Change.Id == id);
            return NotificationPayloads.Read(latest.Change)!;
        }
    }
}
