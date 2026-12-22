using Backlog.SharedKernel.Handlers;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Extensions;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;

using static Backlog.Modules.Notifications.UnitTests.Drafts;

namespace Backlog.Modules.Notifications.UnitTests;

/// <summary>
/// <see cref="NotificationSnapshotReads"/>, what the sync exchange reads off the owner instance
/// (local ADR 0039): the open notifications and any one as it stands, whole, and only on an
/// owner.
/// </summary>
public sealed class NotificationReplicationTests
{
    private readonly InMemoryNotificationRepository _store = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_open_notifications_are_read_whole_and_a_settled_one_is_read_as_it_stands()
    {
        await using var provider = Owner();
        var notifications = provider.GetRequiredService<NotificationPublishing>();
        var replication = provider.GetRequiredService<NotificationSnapshotReads>();

        var asked = Assert.IsType<Ok<Guid>>((await notifications.Publish.Handle(new PublishNotification.Command(Question()), Cancellation).ToIdAsync()).Value).Value;
        var told = Assert.IsType<Ok<Guid>>((await notifications.Publish.Handle(new PublishNotification.Command(Alert()), Cancellation).ToIdAsync()).Value).Value;
        await provider.GetRequiredService<ICommandHandler<AcknowledgeNotification.Command, Result>>().Handle(new AcknowledgeNotification.Command(told), Cancellation);

        var open = Assert.Single(await replication.ListOpen.Handle(new ListOpenNotifications.Query(), Cancellation));
        Assert.Equal(asked, open.Id);
        Assert.Equal(Drafts.Owner, open.OwnerInstanceId);
        Assert.Equal(NotificationKind.Question, open.Kind);
        Assert.Equal(Session, open.Subject);
        Assert.Equal(["yes", "no"], open.AnswerSpec!.Choices.Select(choice => choice.Id));

        var settled = await replication.Get.Handle(new GetNotificationSnapshot.Query(told), Cancellation);
        Assert.NotNull(settled);
        Assert.Equal(NotificationState.Acknowledged, settled.State);
        Assert.NotNull(settled.SettledAt);

        Assert.Null(await replication.Get.Handle(new GetNotificationSnapshot.Query(Guid.NewGuid()), Cancellation));
    }

    [Fact]
    public async Task The_settled_listing_holds_only_the_notifications_that_left_open_since_the_time_asked()
    {
        await using var provider = Owner();
        var notifications = provider.GetRequiredService<NotificationPublishing>();
        var replication = provider.GetRequiredService<NotificationSnapshotReads>();
        var settled = provider.GetRequiredService<IQueryHandler<ListSettledNotificationIds.Query, IReadOnlyList<Guid>>>();

        Assert.IsType<Ok<Guid>>((await notifications.Publish.Handle(new PublishNotification.Command(Question()), Cancellation).ToIdAsync()).Value);
        var told = Assert.IsType<Ok<Guid>>((await notifications.Publish.Handle(new PublishNotification.Command(Alert()), Cancellation).ToIdAsync()).Value).Value;
        await provider.GetRequiredService<ICommandHandler<AcknowledgeNotification.Command, Result>>().Handle(new AcknowledgeNotification.Command(told), Cancellation);
        var settledAt = (await replication.Get.Handle(new GetNotificationSnapshot.Query(told), Cancellation))!.SettledAt!.Value;

        Assert.Equal(told, Assert.Single(await settled.Handle(new ListSettledNotificationIds.Query(settledAt), Cancellation)));
        Assert.Empty(await settled.Handle(new ListSettledNotificationIds.Query(settledAt.AddTicks(1)), Cancellation));
    }

    [Fact]
    public async Task An_accepted_answer_is_part_of_the_snapshot()
    {
        await using var provider = Owner();
        var id = Assert.IsType<Ok<Guid>>((await provider.GetRequiredService<NotificationPublishing>().Publish.Handle(new PublishNotification.Command(Question()), Cancellation).ToIdAsync()).Value).Value;

        await provider.GetRequiredService<ICommandHandler<AcceptNotificationReply.Command, Result<NotificationAnswer>>>().Handle(
            new AcceptNotificationReply.Command(new NotificationReply(Guid.NewGuid(), id, Drafts.Owner, Phone, ["yes"], null, Now)),
            Cancellation);

        var snapshot = await provider.GetRequiredService<NotificationSnapshotReads>().Get.Handle(new GetNotificationSnapshot.Query(id), Cancellation);
        Assert.Equal(NotificationState.Answered, snapshot!.State);
        Assert.Equal(["yes"], snapshot.Answer!.ChoiceIds);
    }

    [Fact]
    public void A_viewer_has_nothing_to_carry()
    {
        var services = new ServiceCollection();
        services.AddNotificationsModule(NotificationsRole.Viewer);

        using var provider = services.BuildServiceProvider();

        Assert.Null(provider.GetService<NotificationSnapshotReads>());
    }

    private ServiceProvider Owner()
    {
        var services = new ServiceCollection();
        services.AddSingleton<INotificationRepository>(_store);
        services.AddSingleton<IDeviceIdentitySource>(new StubDeviceIdentity(new(Drafts.Owner, "WORKSTATION-01")));
        services.AddNotificationsModule();

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
    }
}
