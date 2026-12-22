using Backlog.Modules.Notifications.Contracts;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Tests;

/// <summary>
/// A test's stand-in for the writes a boundary sends Notifications (<see cref="NotificationPublishing"/>): the
/// test writes the four calls, and this hands each use case's command or query to them.
/// </summary>
internal interface IPublishingDouble :
    ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>>,
    ICommandHandler<CloseNotification.Command, Result>,
    ICommandHandler<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>>,
    IQueryHandler<GetNotificationAnswer.Query, Result<NotificationAnswer?>>
{
    Task<Result<Guid>> PublishAsync(NotificationDraft draft, CancellationToken cancellationToken = default);

    Task<Result> CloseAsync(Guid notificationId, string? reason = null, CancellationToken cancellationToken = default);

    Task<Result<int>> CloseForSubjectAsync(NotificationSubject subject, string reason, CancellationToken cancellationToken = default);

    Task<Result<NotificationAnswer?>> GetAnswerAsync(Guid notificationId, CancellationToken cancellationToken = default);

    async Task<Result<PublishNotification.Response>> ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>>.Handle(
        PublishNotification.Command command, CancellationToken cancellationToken) =>
        (await PublishAsync(command.Draft, cancellationToken).ConfigureAwait(false)) switch
        {
            Ok<Guid>(var id) => new PublishNotification.Response(id),
            Failure { Error: var error } => Result.Failure<PublishNotification.Response>(error),
            _ => throw new InvalidOperationException("A result is a success or a failure."),
        };

    Task<Result> ICommandHandler<CloseNotification.Command, Result>.Handle(CloseNotification.Command command, CancellationToken cancellationToken) =>
        CloseAsync(command.NotificationId, command.Reason, cancellationToken);

    async Task<Result<CloseNotificationsForSubject.Response>> ICommandHandler<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>>.Handle(
        CloseNotificationsForSubject.Command command, CancellationToken cancellationToken) =>
        (await CloseForSubjectAsync(command.Subject, command.Reason, cancellationToken).ConfigureAwait(false)) switch
        {
            Ok<int>(var closed) => new CloseNotificationsForSubject.Response(closed),
            Failure { Error: var error } => Result.Failure<CloseNotificationsForSubject.Response>(error),
            _ => throw new InvalidOperationException("A result is a success or a failure."),
        };

    Task<Result<NotificationAnswer?>> IQueryHandler<GetNotificationAnswer.Query, Result<NotificationAnswer?>>.Handle(
        GetNotificationAnswer.Query query, CancellationToken cancellationToken) =>
        GetAnswerAsync(query.NotificationId, cancellationToken);
}

/// <summary>A test's stand-in for a notifications screen's use cases (<see cref="NotificationScreen"/>).</summary>
internal interface IScreenDouble :
    IQueryHandler<ListNotifications.Query, IReadOnlyList<NotificationView>>,
    ICommandHandler<AnswerNotification.Command, Result<NotificationAnswer>>,
    ICommandHandler<AcknowledgeNotification.Command, Result>,
    INotificationChangeNotice,
    IDeviceIdentitySource
{
    DeviceIdentity ThisDevice { get; }

    Task<IReadOnlyList<NotificationView>> ListAsync(CancellationToken cancellationToken = default);

    Task<Result<NotificationAnswer>> AnswerAsync(
        Guid notificationId,
        IReadOnlyList<string> choiceIds,
        string? text,
        string? note = null,
        CancellationToken cancellationToken = default);

    Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default);

    DeviceIdentity IDeviceIdentitySource.Current => ThisDevice;

    Task<IReadOnlyList<NotificationView>> IQueryHandler<ListNotifications.Query, IReadOnlyList<NotificationView>>.Handle(
        ListNotifications.Query query, CancellationToken cancellationToken) => ListAsync(cancellationToken);

    Task<Result<NotificationAnswer>> ICommandHandler<AnswerNotification.Command, Result<NotificationAnswer>>.Handle(
        AnswerNotification.Command command, CancellationToken cancellationToken) =>
        AnswerAsync(command.NotificationId, command.ChoiceIds, command.Text, command.Note, cancellationToken);

    Task<Result> ICommandHandler<AcknowledgeNotification.Command, Result>.Handle(AcknowledgeNotification.Command command, CancellationToken cancellationToken) =>
        AcknowledgeAsync(command.NotificationId, cancellationToken);
}

/// <summary>A test's stand-in for the reads of whole notifications (<see cref="NotificationSnapshotReads"/>).</summary>
internal interface ISnapshotsDouble :
    IQueryHandler<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>>,
    IQueryHandler<GetNotificationSnapshot.Query, NotificationSnapshot?>
{
    Task<IReadOnlyList<NotificationSnapshot>> ListOpenAsync(CancellationToken cancellationToken = default);

    Task<NotificationSnapshot?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<NotificationSnapshot>> IQueryHandler<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>>.Handle(
        ListOpenNotifications.Query query, CancellationToken cancellationToken) => ListOpenAsync(cancellationToken);

    Task<NotificationSnapshot?> IQueryHandler<GetNotificationSnapshot.Query, NotificationSnapshot?>.Handle(
        GetNotificationSnapshot.Query query, CancellationToken cancellationToken) => GetAsync(query.NotificationId, cancellationToken);
}

/// <summary>A stand-in as the parameter the code under test takes.</summary>
internal static class NotificationPortDoubles
{
    public static NotificationPublishing AsPublishing(this IPublishingDouble port) => new(port, port, port, port);

    public static NotificationScreen AsScreen(this IScreenDouble screen) => new(screen, screen, screen, screen, screen);

    public static NotificationSnapshotReads AsSnapshots(this ISnapshotsDouble snapshots) => new(snapshots, snapshots);
}
