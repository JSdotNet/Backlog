using Backlog.Modules.Notifications.Contracts;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Notifications.Services;

/// <summary>
/// Hands an accepted, already stored answer to the <see cref="INotificationAnswerHandler"/>
/// registered for its source, marking it delivered only once every handler returned, and
/// replays the rest through <see cref="ReplayAsync"/>, which <see cref="ReplayNotificationAnswers"/> sends at
/// startup and when a source asks. Called only from inside a command, so the delivered mark it stores is
/// announced with that command's change. One delivery at a time,
/// each re-reading the stored notification first. Logs carry id and source, never content.
/// </summary>
/// <remarks>Term: .devbook/domain/notifications/domain.md#answer</remarks>
public sealed partial class AnswerDelivery(
    IEnumerable<INotificationAnswerHandler> handlers,
    INotificationRepository repository,
    TimeProvider time,
    ILogger<AnswerDelivery>? logger = null) : IDisposable
{
    private readonly IReadOnlyList<INotificationAnswerHandler> _handlers = [.. handlers];
    private readonly ILogger _logger = logger ?? NullLogger<AnswerDelivery>.Instance;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Hands the stored answer of notification <paramref name="notificationId"/> to its
    /// source's handlers, unless it was handed over already, and answers whether they all took it.</summary>
    public async Task<bool> DeliverAsync(Guid notificationId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var notification = await repository.GetAsync(notificationId, cancellationToken).ConfigureAwait(false);
            if (notification is null || notification.Answer is not { } answer || !notification.AwaitsDelivery) return false;

            var targets = _handlers
                .Where(handler => string.Equals(handler.Source, notification.Source.Context, StringComparison.Ordinal))
                .ToList();

            if (targets.Count == 0) return false;

            foreach (var handler in targets)
            {
                try
                {
                    await handler.HandleAnswerAsync(answer, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogHandlerDidNotTakeAnswer(
                        _logger,
                        exception,
                        notification.Source.Context,
                        notification.Id);
                    return false;
                }
            }

            // A switch expression, so CS8509 proves both cases handled.
            var marked = notification.MarkAnswerDelivered(time.GetUtcNow()) switch
            {
                Ok => true,
                Failure => false,
            };
            if (!marked) return false;

            await repository.SaveAsync(notification, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Hands every stored answer no handler has taken yet to its source's handlers, and
    /// answers how many were taken. One that fails is logged and left for the next start; the
    /// rest still go.</summary>
    public async Task<int> ReplayAsync(CancellationToken cancellationToken = default)
    {
        var delivered = 0;

        foreach (var notification in await repository.ListAwaitingDeliveryAsync(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                if (await DeliverAsync(notification.Id, cancellationToken).ConfigureAwait(false)) delivered++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogAnswerNotReplayed(_logger, exception, notification.Id);
            }
        }

        return delivered;
    }

    public void Dispose() => _gate.Dispose();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The {Source} handler did not take the answer to notification {NotificationId}; it is replayed on the next start.")]
    private static partial void LogHandlerDidNotTakeAnswer(ILogger logger, Exception exception, string source, Guid notificationId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The answer to notification {NotificationId} was not replayed; it is tried again on the next start.")]
    private static partial void LogAnswerNotReplayed(ILogger logger, Exception exception, Guid notificationId);
}
