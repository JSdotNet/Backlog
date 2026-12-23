using System.ComponentModel.DataAnnotations;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.Validation;

namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// Publishes an alert or a question owned by this instance, and answers its id (local ADR 0039 §1); the
/// publishing desktop becomes the owner instance. Refused when the draft breaks a rule of
/// <c>.devbook/domain/notifications/domain.invariants.md</c> — a question without a subject or an answer
/// spec (<c>notification.question_incomplete</c>), content past its bounds
/// (<c>notification.content_too_long</c>) — when the <see cref="NotificationsFeatures.Notifications"/>
/// flag is off on this device (<c>notifications.not_available</c>), and on a viewer
/// (<c>notifications.viewer_only</c>); the draft is judged before either. Nothing is stored when it is
/// refused. A draft that names its id and breaks no rule publishes once: publishing it again changes
/// nothing and answers the same id.
/// </summary>
/// <remarks>Term: .devbook/domain/notifications/domain.md#notification</remarks>
public static class PublishNotification
{
    [ValidatableType]
    [OutsideUnitOfWork(NotificationWrites.CommitUnderTheGate)]
    public sealed record Command([Required] NotificationDraft Draft);

    /// <param name="Id">The published notification's id.</param>
    public sealed record Response(Guid Id);
}
