using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// The writes a context that publishes notifications sends, in one parameter (local ADR 0085 §6): a class
/// that publishes, closes and reads an answer takes this rather than four handlers. Data only — each is
/// the use case's own handler, sent as any other.
/// </summary>
public sealed record NotificationPublishing(
    ICommandHandler<PublishNotification.Command, Result<PublishNotification.Response>> Publish,
    ICommandHandler<CloseNotification.Command, Result> Close,
    ICommandHandler<CloseNotificationsForSubject.Command, Result<CloseNotificationsForSubject.Response>> CloseForSubject,
    IQueryHandler<GetNotificationAnswer.Query, Result<NotificationAnswer?>> GetAnswer);

/// <summary>
/// What a screen of the person's notifications sends and hears, in one parameter: the list, an answer and
/// an acknowledgement given on this device, the change notice, and this device.
/// </summary>
public sealed record NotificationScreen(
    IQueryHandler<ListNotifications.Query, IReadOnlyList<NotificationView>> List,
    ICommandHandler<AnswerNotification.Command, Result<NotificationAnswer>> Answer,
    ICommandHandler<AcknowledgeNotification.Command, Result> Acknowledge,
    INotificationChangeNotice Notice,
    IDeviceIdentitySource Device);

/// <summary>The reads of whole notifications another context mirrors, in one parameter: the open ones and one
/// by id.</summary>
public sealed record NotificationSnapshotReads(
    IQueryHandler<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>> ListOpen,
    IQueryHandler<GetNotificationSnapshot.Query, NotificationSnapshot?> Get);

/// <summary>A use case's answer in the shape a caller reads it: the published id, the count closed.</summary>
public static class NotificationResults
{
    /// <summary>The id <see cref="PublishNotification"/> answered, or its refusal.</summary>
    public static Result<Guid> ToId(this Result<PublishNotification.Response> result) => result switch
    {
        Ok<PublishNotification.Response>(var published) => published.Id,
        Failure { Error: var error } => Result.Failure<Guid>(error),
        _ => throw new InvalidOperationException("A result is a success or a failure."),
    };

    /// <summary>How many <see cref="CloseNotificationsForSubject"/> closed, or its refusal.</summary>
    public static Result<int> ToCount(this Result<CloseNotificationsForSubject.Response> result) => result switch
    {
        Ok<CloseNotificationsForSubject.Response>(var closed) => closed.Closed,
        Failure { Error: var error } => Result.Failure<int>(error),
        _ => throw new InvalidOperationException("A result is a success or a failure."),
    };

    /// <summary><see cref="ToId"/> once the publish has answered.</summary>
    public static async Task<Result<Guid>> ToIdAsync(this Task<Result<PublishNotification.Response>> published) =>
        (await published.ConfigureAwait(false)).ToId();

    /// <summary><see cref="ToCount"/> once the close has answered.</summary>
    public static async Task<Result<int>> ToCountAsync(this Task<Result<CloseNotificationsForSubject.Response>> closed) =>
        (await closed.ConfigureAwait(false)).ToCount();

    /// <summary>How many answers <see cref="ReplayNotificationAnswers"/> handed over, once it has answered.</summary>
    public static async Task<int> TakenAsync(this Task<ReplayNotificationAnswers.Response> replayed) =>
        (await replayed.ConfigureAwait(false)).Taken;
}
