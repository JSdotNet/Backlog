using Backlog.SharedKernel.Handlers;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Extensions;
using Backlog.Modules.Notifications.Sync;
using Backlog.Modules.Notifications.UnitTests.Mcp;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.DataTransferObjects.Notifications;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Notifications.UnitTests.Sync;

/// <summary>
/// The Notifications context's answers to Sync's notification ports (local ADR 0085 §11):
/// <see cref="NotificationReplication"/> decides whether a reply's owner may act, maps the gate's
/// refusals to the published reasons and closes a notification owned elsewhere — or says it keeps
/// none — and <see cref="PairingNotices"/> raises the pairing question through the owner's port.
/// </summary>
public sealed class NotificationSyncReplicationTests
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Owner = Guid.Parse("7f3a0000-0000-0000-0000-0000000000aa");

    private static readonly Guid Phone = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public void A_reply_stamped_with_another_owner_is_refused_as_a_foreign_owner()
    {
        var replication = ExchangeDoubles.Replication(new Snapshots(), new Replies());

        var same = replication.CheckOwner(Owner, Owner);
        var other = replication.CheckOwner(Guid.Parse("99999999-9999-9999-9999-999999999999"), Owner);

        Assert.Equal(NotificationReplyOutcome.Accepted, same.Outcome);
        Assert.Equal(NotificationReplyOutcome.Refused, other.Outcome);
        Assert.Equal(new NotificationReplyRefusal(NotificationReplyReasons.Invalid, "reply.foreign_owner", NotificationsErrors.ReplyForeignOwner().Message), other.Refusal);
    }

    [Fact]
    public void A_reply_from_a_device_not_paired_now_is_refused_as_invalid()
    {
        var refused = ExchangeDoubles.Replication(new Snapshots(), new Replies()).RefuseUnpairedDevice();

        Assert.Equal(NotificationReplyOutcome.Refused, refused.Outcome);
        Assert.Equal(NotificationReplyReasons.Invalid, refused.Refusal!.Reason);
        Assert.Equal("reply.unpaired_device", refused.Refusal.Code);
    }

    [Fact]
    public async Task The_gate_s_refusal_reaches_the_exchange_with_its_reason_and_the_device_it_came_from()
    {
        var replies = new Replies { Answer = NotificationsErrors.AlreadyAnswered() };
        var replication = ExchangeDoubles.Replication(new Snapshots(), replies);
        var post = new NotificationReplyPost(Guid.CreateVersion7(), Guid.CreateVersion7(), Owner, ["yes"], null, Noon);

        var result = await replication.AcceptReplyAsync(post, Phone, Cancellation);

        Assert.Equal(NotificationReplyOutcome.Refused, result.Outcome);
        Assert.Equal(NotificationReplyReasons.AlreadyAnswered, result.Refusal!.Reason);
        Assert.Equal("notification.already_answered", result.Refusal.Code);
        Assert.Equal("The question is already answered.", result.Refusal.Message);
        var handed = Assert.Single(replies.Handed);
        Assert.Equal((post.Id, Phone), (handed.Id, handed.DeviceId));
    }

    public static TheoryData<string, string, string, string> RuleRefusals => new()
    {
        { NotificationRuleIds.ClosedQuestionTakesNoReply, NotificationReplyReasons.Closed, "reply.closed", "The question was closed, so it takes no answer." },
        { NotificationRuleIds.OwnerOnlyQuestionTakesOwnersReply, NotificationReplyReasons.Invalid, "reply.owner_only", "This question is answered only on the desktop that asked it." },
        { NotificationRuleIds.FitsTheAnswerSpec, NotificationReplyReasons.Invalid, "reply.invalid", "The reply picks a choice the question does not offer." },
        { NotificationRuleIds.StateMovesOnceFromOpen, NotificationReplyReasons.Invalid, "notification.wrong_kind", "An alert is acknowledged, not answered." },
    };

    [Theory]
    [MemberData(nameof(RuleRefusals))]
    public async Task A_refusal_a_rule_made_reaches_the_replica_under_the_code_it_always_published(string rule, string reason, string code, string message)
    {
        var replies = new Replies { Answer = Error.Validation(rule, message) };
        var replication = ExchangeDoubles.Replication(new Snapshots(), replies);
        var post = new NotificationReplyPost(Guid.CreateVersion7(), Guid.CreateVersion7(), Owner, ["yes"], null, Noon);

        var result = await replication.AcceptReplyAsync(post, Phone, Cancellation);

        Assert.Equal(NotificationReplyOutcome.Refused, result.Outcome);
        Assert.Equal((reason, code, message), (result.Refusal!.Reason, result.Refusal.Code, result.Refusal.Message));
    }

    /// <summary>A reply to an alert is an acknowledgement (local ADR 0039 §2): it goes to the
    /// owner's acknowledgement, never to the answer gate, and is taken as accepted.</summary>
    [Fact]
    public async Task A_reply_to_an_alert_is_handed_to_the_owner_as_an_acknowledgement_and_accepted()
    {
        var alert = Alert(Guid.CreateVersion7());
        var replies = new Replies();
        var replication = ExchangeDoubles.Replication(new Snapshots(alert), replies);
        var post = new NotificationReplyPost(Guid.CreateVersion7(), alert.Id, Owner, [], null, Noon);

        var result = await replication.AcceptReplyAsync(post, Phone, Cancellation);

        Assert.Equal(NotificationReplyOutcome.Accepted, result.Outcome);
        Assert.Empty(replies.Handed);
        Assert.Equal((post.Id, Phone), Assert.Single(replies.Acknowledged));
    }

    [Fact]
    public async Task An_acknowledgement_after_the_alert_closed_reaches_the_exchange_as_closed()
    {
        var alert = Alert(Guid.CreateVersion7());
        var replies = new Replies { Acknowledgement = NotificationsErrors.ReplyClosed(NotificationKind.Alert) };
        var replication = ExchangeDoubles.Replication(new Snapshots(alert), replies);

        var result = await replication.AcceptReplyAsync(new NotificationReplyPost(Guid.CreateVersion7(), alert.Id, Owner, [], null, Noon), Phone, Cancellation);

        Assert.Equal(NotificationReplyOutcome.Refused, result.Outcome);
        Assert.Equal(NotificationReplyReasons.Closed, result.Refusal!.Reason);
        Assert.Equal("reply.closed", result.Refusal.Code);
    }

    [Fact]
    public async Task A_head_without_the_owner_s_notifications_keeps_no_notification_owned_elsewhere()
    {
        var outcome = await ExchangeDoubles.Replication(new Snapshots(), new Replies())
            .CloseOwnedElsewhereAsync(Guid.CreateVersion7(), Cancellation);

        Assert.Equal(OwnedElsewhereOutcome.NotKept, outcome);
    }

    [Fact]
    public async Task A_notification_owned_elsewhere_is_closed_with_its_reason_or_reported_not_closed()
    {
        var notifications = new FakeNotifications();
        var open = notifications.Seed(NotificationState.Open);
        var replication = ExchangeDoubles.Replication(new Snapshots(), new Replies(), owner: notifications);

        Assert.Equal(OwnedElsewhereOutcome.Closed, await replication.CloseOwnedElsewhereAsync(open, Cancellation));
        Assert.Equal(OwnedElsewhereOutcome.NotClosed, await replication.CloseOwnedElsewhereAsync(open, Cancellation));
        Assert.Equal((open, NotificationReplication.OwnedElsewhereReason), Assert.Single(notifications.Closed));
    }

    [Fact]
    public async Task A_head_without_notifications_raises_no_pairing_question()
    {
        var notices = new PairingNotices();

        Assert.Equal(PairingNoticeOutcome.NotKept, (await notices.AskAsync(Guid.CreateVersion7(), Phone, "Pixel", Cancellation)).Outcome);
        Assert.Equal(PairingNoticeOutcome.NotKept, (await notices.CloseAsync(Guid.CreateVersion7(), Cancellation)).Outcome);
    }

    [Fact]
    public async Task The_pairing_question_is_published_or_its_refusal_reported()
    {
        var notifications = new FakeNotifications();
        var refusing = new FakeNotifications { PublishAnswer = Error.Conflict("x.refused", "Not now.") };

        var asked = await new PairingNotices(new PairingNoticeHandlers(notifications, notifications)).AskAsync(Guid.CreateVersion7(), Phone, "Pixel", Cancellation);
        var refused = await new PairingNotices(new PairingNoticeHandlers(refusing, refusing)).AskAsync(Guid.CreateVersion7(), Phone, "Pixel", Cancellation);

        Assert.Equal(PairingNoticeOutcome.Done, asked.Outcome);
        Assert.Single(notifications.Published);
        Assert.Equal(new PairingNoticeResult(PairingNoticeOutcome.Refused, "Not now."), refused);
    }

    /// <summary>The exchange names the notifications by id alone, so whatever object it holds
    /// for one — the owner's, a decorator's, a double's — the batch resolves; one no longer held
    /// is left out and goes out as not known (review s7 round 1).</summary>
    [Fact]
    public async Task The_repository_of_each_notification_is_worked_out_from_its_id_and_one_no_longer_held_is_left_out()
    {
        var backlog = Alert(Guid.CreateVersion7());
        var brain = Alert(Guid.CreateVersion7());
        var gone = Guid.CreateVersion7();
        var repositories = new Repositories(new Dictionary<Guid, string?> { [backlog.Id] = "backlog", [brain.Id] = null });
        var replication = ExchangeDoubles.Replication(new Snapshots(backlog, brain), new Replies(), repositories: repositories);

        var resolved = await replication.RepositoriesOfAsync([backlog.Id, brain.Id, gone], Cancellation);

        Assert.Equal([backlog.Id, brain.Id], repositories.Handed);
        Assert.Equal(new PublishedRepository("backlog"), resolved[backlog.Id]);
        Assert.True(resolved[brain.Id].IsBrain);
        Assert.False(resolved.ContainsKey(gone));
    }

    [Fact]
    public async Task Without_a_repository_source_every_notification_is_not_known()
    {
        var alert = Alert(Guid.CreateVersion7());

        var resolved = await ExchangeDoubles.Replication(new Snapshots(alert), new Replies()).RepositoriesOfAsync([alert.Id], Cancellation);

        Assert.Empty(resolved);
    }

    [Fact]
    public void Adding_the_notifications_sync_answers_the_sync_ports()
    {
        var services = new ServiceCollection()
            .AddSingleton<IQueryHandler<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>>>(new Snapshots())
            .AddSingleton<IQueryHandler<GetNotificationSnapshot.Query, NotificationSnapshot?>>(new Snapshots())
            .AddSingleton<IQueryHandler<ListSettledNotificationIds.Query, IReadOnlyList<Guid>>>(new Snapshots())
            .AddSingleton<ICommandHandler<AcceptNotificationReply.Command, Result<NotificationAnswer>>>(new Replies())
            .AddSingleton<ICommandHandler<AcknowledgeNotificationReply.Command, Result>>(new Replies())
            .AddNotificationsSync();

        using var provider = services.BuildServiceProvider();

        Assert.IsType<NotificationReplication>(provider.GetRequiredService<INotificationReplication>());
        Assert.IsType<PairingNotices>(provider.GetRequiredService<IPairingNotices>());
    }

    private static NotificationSnapshot Alert(Guid id) =>
        new(
            id,
            Owner,
            new NotificationSource("mcp", id.ToString("D")),
            Subject: null,
            NotificationKind.Alert,
            NotificationSeverity.Info,
            "Build finished",
            "All green.",
            "Nothing to do.",
            AnswerSpec: null,
            DeepLink: null,
            IsPrivate: false,
            CreatedAt: Noon,
            State: NotificationState.Open,
            SettledAt: null,
            CloseReason: null,
            Answer: null);

    private sealed class Snapshots(params NotificationSnapshot[] held) : SnapshotReadsDouble
    {
        public override Task<IReadOnlyList<NotificationSnapshot>> ListOpenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<NotificationSnapshot>>(held);

        public override Task<NotificationSnapshot?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(held.FirstOrDefault(snapshot => snapshot.Id == notificationId));

        public override Task<IReadOnlyList<Guid>> ListSettledIdsSinceAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([.. held.Where(snapshot => snapshot.State != NotificationState.Open && snapshot.SettledAt >= settledSince).Select(snapshot => snapshot.Id)]);
    }

    /// <summary>Answers an alias per id it is handed, and records what it was handed.</summary>
    private sealed class Repositories(IReadOnlyDictionary<Guid, string?> aliases) : INotificationRepositorySource
    {
        public List<Guid> Handed { get; } = [];

        public Task<IReadOnlyDictionary<Guid, string?>> ResolveAsync(IReadOnlyList<NotificationSnapshot> notifications, CancellationToken cancellationToken = default)
        {
            Handed.AddRange(notifications.Select(notification => notification.Id));
            return Task.FromResult<IReadOnlyDictionary<Guid, string?>>(
                notifications.Where(notification => aliases.ContainsKey(notification.Id)).ToDictionary(notification => notification.Id, notification => aliases[notification.Id]));
        }
    }

    private sealed class Replies : RepliesDouble
    {
        public Error? Answer { get; init; }

        public List<(Guid Id, Guid DeviceId)> Handed { get; } = [];

        public override Task<Result<NotificationAnswer>> AcceptReplyAsync(NotificationReply reply, CancellationToken cancellationToken = default)
        {
            Handed.Add((reply.Id, reply.FromDeviceId));
            return Task.FromResult(Answer is { } refusal
                ? Result.Failure<NotificationAnswer>(refusal)
                : Result.Success(new NotificationAnswer(reply.NotificationId, new NotificationSource("mcp", "k"), reply.Id, reply.FromDeviceId, reply.ChoiceIds, reply.Text, reply.RepliedAt)));
        }

        public Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Error? Acknowledgement { get; init; }

        public List<(Guid Id, Guid DeviceId)> Acknowledged { get; } = [];

        public override Task<Result> AcknowledgeAsync(NotificationReply acknowledgement, CancellationToken cancellationToken = default)
        {
            Acknowledged.Add((acknowledgement.Id, acknowledgement.FromDeviceId));
            return Task.FromResult(Acknowledgement is { } refusal ? Result.Failure(refusal) : Result.Success());
        }
    }
}
