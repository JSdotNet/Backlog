namespace Backlog.Modules.Notifications.Contracts;

/// <summary>
/// Registered by each context that asks questions, for its source name
/// (<see cref="NotificationSource.Context"/>), with <c>AddNotificationAnswerHandler&lt;T&gt;()</c>.
/// Delivery is at least once, so <see cref="HandleAnswerAsync"/> is idempotent on
/// <see cref="NotificationAnswer.NotificationId"/>.
/// </summary>
/// <remarks>
/// Term: .devbook/domain/notifications/domain.md#answer
/// Answers are handed over one at a time: start follow-up notification work, never await it here.
/// </remarks>
public interface INotificationAnswerHandler
{
    /// <summary>The source context this handler answers for.</summary>
    string Source { get; }

    Task HandleAnswerAsync(NotificationAnswer answer, CancellationToken cancellationToken = default);
}
