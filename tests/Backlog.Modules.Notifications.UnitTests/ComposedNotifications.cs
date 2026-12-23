using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Extensions;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Notifications.UnitTests;

/// <summary>
/// The module composed as a host composes it — <see cref="NotificationsModuleRegistration.AddNotificationsModule"/>
/// over the test's store, device, delivery and clock — with each use case sent through its handler and its
/// pipeline, so a test drives what a caller drives and hears the notice a caller hears. The method names are
/// the tests' shorthand for the commands and queries they send; nothing here decides anything.
/// </summary>
internal sealed class ComposedNotifications : IDisposable
{
    private readonly ServiceProvider _services;

    public ComposedNotifications(
        INotificationRepository store,
        IDeviceIdentitySource device,
        AnswerDelivery delivery,
        TimeProvider time,
        IAppFeatureSettings? flags = null,
        NotificationsRole role = NotificationsRole.Owner)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(store);
        if (store is INotificationReads reads) services.AddSingleton(reads);
        services.AddSingleton(device);
        services.AddSingleton(time);
        services.AddSingleton(delivery);
        if (flags is not null) services.AddSingleton(flags);
        services.AddNotificationsModule(role);

        _services = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        Device = device;
    }

    public IDeviceIdentitySource Device { get; }

    public DeviceIdentity ThisDevice => Device.Current;

    public INotificationChangeNotice Notice => Get<INotificationChangeNotice>();

    public event EventHandler<NotificationChanged>? Changed
    {
        add => Notice.Changed += value;
        remove => Notice.Changed -= value;
    }

    public NotificationPublishing Publishing => Get<NotificationPublishing>();

    public NotificationScreen Screen => Get<NotificationScreen>();

    public NotificationSnapshotReads Snapshots => Get<NotificationSnapshotReads>();

    public static implicit operator NotificationPublishing(ComposedNotifications composed) => Of(composed).Publishing;

    public static implicit operator NotificationScreen(ComposedNotifications composed) => Of(composed).Screen;

    public static implicit operator NotificationSnapshotReads(ComposedNotifications composed) => Of(composed).Snapshots;

    public T Get<T>()
        where T : notnull => _services.GetRequiredService<T>();

    public NotificationsStartup Startup(params INotificationSubjectProbe[] probes) => new(
        Get<INotificationRepository>(),
        Get<ICommandHandler<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>>>(),
        Device,
        Get<ICommandHandler<ReplayNotificationAnswers.Command, ReplayNotificationAnswers.Response>>(),
        probes);

    public Task<Result<Guid>> PublishAsync(NotificationDraft draft, CancellationToken cancellationToken = default) =>
        Command<PublishNotification.Command, Result<PublishNotification.Response>>(new(draft), cancellationToken).ToIdAsync();

    public Task<Result> CloseAsync(Guid notificationId, string? reason = null, CancellationToken cancellationToken = default) =>
        Command<CloseNotification.Command, Result>(new(notificationId, reason), cancellationToken);

    public Task<Result<int>> CloseForSubjectAsync(NotificationSubject subject, string reason, CancellationToken cancellationToken = default) =>
        Command<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>>(new(subject, reason), cancellationToken).ToCountAsync();

    public Task<Result<NotificationAnswer?>> GetAnswerAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
        Query<GetNotificationAnswer.Query, Result<NotificationAnswer?>>(new(notificationId), cancellationToken);

    public Task<Result<NotificationStatus>> GetStatusAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
        Query<GetNotificationStatus.Query, Result<NotificationStatus>>(new(notificationId), cancellationToken);

    public Task<Result<NotificationAnswer>> AcceptReplyAsync(NotificationReply reply, CancellationToken cancellationToken = default) =>
        Command<AcceptNotificationReply.Command, Result<NotificationAnswer>>(new(reply), cancellationToken);

    public Task<Result> AcknowledgeAsync(NotificationReply acknowledgement, CancellationToken cancellationToken = default) =>
        Command<AcknowledgeNotificationReply.Command, Result>(new(acknowledgement), cancellationToken);

    public Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
        Command<AcknowledgeNotification.Command, Result>(new(notificationId), cancellationToken);

    public Task<Result<NotificationAnswer>> AnswerAsync(
        Guid notificationId,
        IReadOnlyList<string> choiceIds,
        string? text,
        CancellationToken cancellationToken = default) =>
        AnswerAsync(notificationId, choiceIds, text, null, cancellationToken);

    public Task<Result<NotificationAnswer>> AnswerAsync(
        Guid notificationId,
        IReadOnlyList<string> choiceIds,
        string? text,
        string? note,
        CancellationToken cancellationToken = default) =>
        Command<AnswerNotification.Command, Result<NotificationAnswer>>(new(notificationId, choiceIds, text, note), cancellationToken);

    public Task<IReadOnlyList<NotificationView>> ListAsync(CancellationToken cancellationToken = default) =>
        Query<ListNotifications.Query, IReadOnlyList<NotificationView>>(new(), cancellationToken);

    public Task<IReadOnlyList<NotificationSnapshot>> ListOpenAsync(CancellationToken cancellationToken = default) =>
        Query<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>>(new(), cancellationToken);

    public Task<NotificationSnapshot?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
        Query<GetNotificationSnapshot.Query, NotificationSnapshot?>(new(notificationId), cancellationToken);

    public Task<ReplayNotificationAnswers.Response> ReplayAsync(CancellationToken cancellationToken = default) =>
        Command<ReplayNotificationAnswers.Command, ReplayNotificationAnswers.Response>(new(), cancellationToken);

    public Task<TResult> Command<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default) =>
        Get<ICommandHandler<TCommand, TResult>>().Handle(command, cancellationToken);

    public Task<TResult> Query<TQuery, TResult>(TQuery query, CancellationToken cancellationToken = default) =>
        Get<IQueryHandler<TQuery, TResult>>().Handle(query, cancellationToken);

    public void Dispose() => _services.Dispose();

    private static ComposedNotifications Of(ComposedNotifications composed) =>
        composed ?? throw new ArgumentNullException(nameof(composed));
}
