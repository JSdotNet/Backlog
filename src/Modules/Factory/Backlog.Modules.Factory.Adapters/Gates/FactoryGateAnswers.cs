using Backlog.Modules.Notifications.Contracts;

namespace Backlog.Modules.Factory.Adapters.Gates;

/// <summary>
/// Takes the answers to the Factory's gate questions for the <c>factory</c> source, so the owner
/// does not replay them on every start. It does nothing with them: the sequencer reads an answer
/// back through <see cref="NotificationPublishing.GetAnswerAsync"/> at the run's next look, so taking one
/// twice is the same as taking it once.
/// </summary>
public sealed class FactoryGateAnswers : INotificationAnswerHandler
{
    /// <inheritdoc />
    public string Source => NotificationGateNotices.Source;

    /// <inheritdoc />
    public Task HandleAnswerAsync(NotificationAnswer answer, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
