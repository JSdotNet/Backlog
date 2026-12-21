using Backlog.Modules.Notifications.Contracts;
using Backlog.SharedKernel.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Tests;

/// <summary>
/// The Notifications use cases a composed host answers, each sent through the handler the host registered:
/// the shorthand a test that drives a whole host uses for the commands and queries it sends. Nothing here
/// decides anything.
/// </summary>
internal sealed class NotificationUseCases(IServiceProvider services)
{
    public Task<Result<Guid>> PublishAsync(NotificationDraft draft, CancellationToken cancellationToken = default) =>
        Command<PublishNotification.Command, Result<PublishNotification.Response>>(new(draft), cancellationToken).ToIdAsync();

    public Task<Result> CloseAsync(Guid notificationId, string? reason = null, CancellationToken cancellationToken = default) =>
        Command<CloseNotification.Command, Result>(new(notificationId, reason), cancellationToken);

    public Task<Result<NotificationAnswer?>> GetAnswerAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
        Query<GetNotificationAnswer.Query, Result<NotificationAnswer?>>(new(notificationId), cancellationToken);

    public Task<Result<NotificationAnswer>> AcceptReplyAsync(NotificationReply reply, CancellationToken cancellationToken = default) =>
        Command<AcceptNotificationReply.Command, Result<NotificationAnswer>>(new(reply), cancellationToken);

    public Task<Result> AcknowledgeAsync(NotificationReply acknowledgement, CancellationToken cancellationToken = default) =>
        Command<AcknowledgeNotificationReply.Command, Result>(new(acknowledgement), cancellationToken);

    public Task<NotificationSnapshot?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
        Query<GetNotificationSnapshot.Query, NotificationSnapshot?>(new(notificationId), cancellationToken);

    public Task<IReadOnlyList<NotificationSnapshot>> ListOpenAsync(CancellationToken cancellationToken = default) =>
        Query<ListOpenNotifications.Query, IReadOnlyList<NotificationSnapshot>>(new(), cancellationToken);

    private Task<TResult> Command<TCommand, TResult>(TCommand command, CancellationToken cancellationToken) =>
        services.GetRequiredService<ICommandHandler<TCommand, TResult>>().Handle(command, cancellationToken);

    private Task<TResult> Query<TQuery, TResult>(TQuery query, CancellationToken cancellationToken) =>
        services.GetRequiredService<IQueryHandler<TQuery, TResult>>().Handle(query, cancellationToken);
}
