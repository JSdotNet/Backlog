using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.Modules.Notifications.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications;

/// <summary>Hands every stored answer no handler has taken yet to its handler, through
/// <see cref="AnswerDelivery"/>; a viewer holds none.</summary>
public sealed class ReplayNotificationAnswersHandler(NotificationsInstance instance, AnswerDelivery delivery)
    : ICommandHandler<ReplayNotificationAnswers.Command, ReplayNotificationAnswers.Response>
{
    public async Task<ReplayNotificationAnswers.Response> Handle(ReplayNotificationAnswers.Command command, CancellationToken cancellationToken = default)
    {
        if (instance.IsViewer) return new ReplayNotificationAnswers.Response(0);

        return new ReplayNotificationAnswers.Response(await delivery.ReplayAsync(cancellationToken).ConfigureAwait(false));
    }
}
