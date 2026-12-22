using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Services;
using Backlog.Modules.Notifications.Sync;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.Time.Testing;

using static Backlog.Modules.Notifications.UnitTests.Drafts;

namespace Backlog.Modules.Notifications.UnitTests;

/// <summary>
/// <see cref="INotificationChangeNotice"/>: every command that stored a notification announces it once,
/// after its writes, whichever channel sent it — never twice for one command, never for a refused one, and
/// never at the cost of the write when a listener throws.
/// </summary>
public sealed class NotificationChangeNoticeTests : IDisposable
{
    private readonly InMemoryNotificationRepository _store = new();
    private readonly FakeTimeProvider _time = new(Now);
    private readonly RecordingAnswerHandler _handler = new();
    private readonly ComposedNotifications _owner;
    private readonly List<NotificationChanged> _heard = [];

    public NotificationChangeNoticeTests()
    {
        _owner = new ComposedNotifications(_store, new StubDeviceIdentity(new(Owner, "WORKSTATION-01")), new AnswerDelivery([_handler], _store, _time), _time);
        _owner.Changed += (_, change) => _heard.Add(change);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _owner.Dispose();

    [Fact]
    public async Task A_publish_raises_exactly_one_notice_marked_new()
    {
        var id = Assert.IsType<Ok<Guid>>((await _owner.PublishAsync(Question(), Ct)).Value).Value;

        var change = Assert.Single(_heard);
        Assert.True(change.IsNew);
        Assert.Equal((id, NotificationState.Open), (change.Notification.Id, change.Notification.State));
    }

    [Fact]
    public async Task An_answer_stored_and_marked_delivered_in_one_command_raises_one_notice_not_new()
    {
        var id = Assert.IsType<Ok<Guid>>((await _owner.PublishAsync(Question(), Ct)).Value).Value;
        _heard.Clear();
        var saves = _store.Saves;

        Assert.IsType<Ok<NotificationAnswer>>((await _owner.AcceptReplyAsync(new NotificationReply(Guid.NewGuid(), id, Owner, Phone, ["yes"], null, Now), Ct)).Value);

        Assert.Equal(2, _store.Saves - saves);
        var change = Assert.Single(_heard);
        Assert.False(change.IsNew);
        Assert.Equal(NotificationState.Answered, change.Notification.State);
    }

    /// <summary>The answer is stored before it is handed on, so a reply whose hand-over is cancelled still
    /// announces the answered notification, once, and the cancellation reaches the caller.</summary>
    [Fact]
    public async Task A_reply_cancelled_after_its_answer_is_stored_still_raises_one_notice()
    {
        var id = Assert.IsType<Ok<Guid>>((await _owner.PublishAsync(Question(), Ct)).Value).Value;
        _heard.Clear();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _handler.CancelsWith = caller;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _owner.AcceptReplyAsync(new NotificationReply(Guid.NewGuid(), id, Owner, Phone, ["yes"], null, Now), caller.Token));

        var change = Assert.Single(_heard);
        Assert.Equal((id, NotificationState.Answered, false), (change.Notification.Id, change.Notification.State, change.IsNew));
    }

    [Fact]
    public async Task A_close_raises_one_notice_not_new()
    {
        var id = Assert.IsType<Ok<Guid>>((await _owner.PublishAsync(Alert(), Ct)).Value).Value;
        _heard.Clear();

        Assert.IsType<Ok>((await _owner.CloseAsync(id, "Done", Ct)).Value);

        var change = Assert.Single(_heard);
        Assert.False(change.IsNew);
        Assert.Equal(NotificationState.Closed, change.Notification.State);
    }

    [Fact]
    public async Task A_refused_write_raises_none()
    {
        Assert.IsType<Failure>((await _owner.PublishAsync(Question() with { Subject = null }, Ct)).Value);
        var id = Assert.IsType<Ok<Guid>>((await _owner.PublishAsync(Alert(), Ct)).Value).Value;
        Assert.IsType<Ok>((await _owner.CloseAsync(id, null, Ct)).Value);
        _heard.Clear();

        Assert.IsType<Failure>((await _owner.CloseAsync(id, null, Ct)).Value);
        Assert.IsType<Failure>((await _owner.AcknowledgeAsync(id, Ct)).Value);

        Assert.Empty(_heard);
    }

    [Fact]
    public async Task A_viewer_refuses_every_write_and_raises_none()
    {
        using var viewer = new ComposedNotifications(_store, new StubDeviceIdentity(new(Owner, "PHONE")), new AnswerDelivery([], _store, _time), _time, role: Extensions.NotificationsRole.Viewer);
        var heard = 0;
        viewer.Changed += (_, _) => heard++;

        Assert.IsType<Failure>((await viewer.PublishAsync(Alert(), Ct)).Value);

        Assert.Equal(0, heard);
    }

    [Fact]
    public async Task Closing_a_subject_raises_one_notice_per_notification_closed()
    {
        await _owner.PublishAsync(Question(), Ct);
        await _owner.PublishAsync(Question(), Ct);
        _heard.Clear();

        Assert.Equal(2, Assert.IsType<Ok<int>>((await _owner.CloseForSubjectAsync(Session, "Ended", Ct)).Value).Value);

        Assert.Equal(2, _heard.Count);
        Assert.Equal(2, _heard.Select(change => change.Notification.Id).Distinct().Count());
        Assert.All(_heard, change => Assert.False(change.IsNew));
    }

    [Fact]
    public async Task A_reply_the_exchange_carries_raises_one_notice_as_any_answer_does()
    {
        var id = Assert.IsType<Ok<Guid>>((await _owner.PublishAsync(Question(), Ct)).Value).Value;
        _heard.Clear();
        var replication = new NotificationReplication(new NotificationExchangeHandlers(
            _owner.Get<IQueryHandler<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>>>(),
            _owner.Get<IQueryHandler<GetNotificationSnapshot.Query, NotificationSnapshot?>>(),
            _owner.Get<IQueryHandler<ListSettledNotificationIds.Query, IReadOnlyList<Guid>>>(),
            _owner.Get<ICommandHandler<AcceptNotificationReply.Command, Result<NotificationAnswer>>>(),
            _owner.Get<ICommandHandler<AcknowledgeNotificationReply.Command, Result>>()));

        await _owner.Get<ICommandHandler<AcceptNotificationReply.Command, Result<NotificationAnswer>>>()
            .Handle(new AcceptNotificationReply.Command(new NotificationReply(Guid.NewGuid(), id, Owner, Phone, ["no"], null, Now)), Ct);
        Assert.NotNull(replication);

        var change = Assert.Single(_heard);
        Assert.False(change.IsNew);
    }

    [Fact]
    public async Task A_listener_that_throws_neither_fails_the_write_nor_keeps_the_notice_from_the_next()
    {
        var after = 0;
        using var owner = new ComposedNotifications(_store, new StubDeviceIdentity(new(Owner, "WORKSTATION-01")), new AnswerDelivery([], _store, _time), _time);
        owner.Changed += (_, _) => throw new InvalidOperationException("A screen fell over.");
        owner.Changed += (_, _) => after++;

        var id = Assert.IsType<Ok<Guid>>((await owner.PublishAsync(Alert(), Ct)).Value).Value;

        Assert.NotNull(await _store.GetAsync(id, Ct));
        Assert.Equal(1, after);
    }

    [Fact]
    public void The_notice_and_its_event_handler_are_never_scoped()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        Extensions.NotificationsModuleRegistration.AddNotificationsModule(services);

        Assert.All(
            services.Where(descriptor => descriptor.ServiceType == typeof(INotificationChangeNotice)
                || descriptor.ServiceType == typeof(NotificationChangeNotice)
                || descriptor.ServiceType == typeof(IDomainEventHandler<Domain.NotificationUpdated>)),
            descriptor => Assert.NotEqual(Microsoft.Extensions.DependencyInjection.ServiceLifetime.Scoped, descriptor.Lifetime));
    }
}
