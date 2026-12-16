using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.DomainModels;
using Backlog.SharedKernel;

namespace Backlog.Modules.Notifications.Services;

/// <summary>
/// The owner instance's <see cref="INotifications"/> and <see cref="INotificationReplies"/>: a
/// desktop publishes notifications it then owns under its <see cref="DeviceIdentity.Id"/>, and is
/// the only instance that changes them or decides their answer (local ADR 0039 §1–2).
/// <para>
/// One change at a time, under one gate, so two replies racing for the same question are
/// processed in turn and the first valid one wins; the second meets an Answered question and is
/// rejected as already answered. A viewer's acknowledgement of an alert passes the same gate: the
/// first settles it and a later one changes nothing. The answer is stored before it is handed to the source's handler,
/// so a handler that is not registered yet, or throws, gets it on the next start
/// (<see cref="AnswerDelivery"/>).
/// </para>
/// </summary>
internal sealed class OwnerNotifications(
    INotificationRepository repository,
    IDeviceIdentitySource device,
    AnswerDelivery delivery,
    TimeProvider time,
    IAppFeatureSettings? features = null) : INotifications, INotificationReplies, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    private Guid Me => device.Current.Id;

    public async Task<Result<Guid>> PublishAsync(NotificationDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);

        if (features is not null && !features.IsEnabled(NotificationsFeatures.Notifications)) return NotificationsErrors.NotAvailable();

        if (draft.Id is not { } named) return await SaveNewAsync(Guid.NewGuid(), draft, cancellationToken).ConfigureAwait(false);

        if (named == Guid.Empty) return NotificationsErrors.IdRequired();

        // A named id is the source saying "this one thing": publishing it again — the next pull of
        // the same question — changes nothing, whatever state the first one reached. Under the
        // gate, so two pulls racing to publish it store it once.
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (await repository.GetAsync(named, cancellationToken).ConfigureAwait(false) is not null) return named;

            return await SaveNewAsync(named, draft, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<Result<Guid>> SaveNewAsync(Guid id, NotificationDraft draft, CancellationToken cancellationToken)
    {
        var published = Notification.Publish(id, Me, draft, time.GetUtcNow());
        return published switch
        {
            Ok<Notification>(var notification) => await SavedAsync(notification).ConfigureAwait(false),
            Failure failure => failure,
        };

        async Task<Result<Guid>> SavedAsync(Notification notification)
        {
            await repository.SaveAsync(notification, cancellationToken).ConfigureAwait(false);
            return notification.Id;
        }
    }

    public Task<Result> CloseAsync(Guid notificationId, string? reason = null, CancellationToken cancellationToken = default) =>
        ChangeAsync(notificationId, notification => notification.Close(Me, reason, time.GetUtcNow()), cancellationToken);

    public async Task<Result<int>> CloseForSubjectAsync(NotificationSubject subject, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subject);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var closed = 0;
            foreach (var notification in await repository.ListOpenAsync(cancellationToken).ConfigureAwait(false))
            {
                if (notification.OwnerInstanceId != Me || !notification.IsAbout(subject)) continue;

                // One that is not closed this time stays as it was and is not counted.
                closed += notification.CloseForSubject(subject, reason, Me, time.GetUtcNow()) switch
                {
                    Ok => await SavedAsync(notification, 1, cancellationToken).ConfigureAwait(false),
                    Failure => 0,
                };
            }

            return closed;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Result<NotificationAnswer?>> GetAnswerAsync(Guid notificationId, CancellationToken cancellationToken = default)
    {
        var notification = await repository.GetAsync(notificationId, cancellationToken).ConfigureAwait(false);

        return notification is null
            ? Result.Failure<NotificationAnswer?>(NotificationsErrors.NotFound(notificationId))
            : Result.Success(notification.Answer);
    }

    public async Task<Result<NotificationAnswer>> AcceptReplyAsync(NotificationReply reply, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reply);

        var accepted = await StoredAsync(reply, cancellationToken).ConfigureAwait(false);

        return accepted switch
        {
            Ok<NotificationAnswer> => await HandedOverAsync(reply.NotificationId, accepted, cancellationToken).ConfigureAwait(false),
            Failure => accepted,
        };
    }

    /// <summary>Accepts <paramref name="reply"/> under the gate and stores the answer, or the
    /// refusal with nothing stored.</summary>
    private async Task<Result<NotificationAnswer>> StoredAsync(NotificationReply reply, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var notification = await repository.GetAsync(reply.NotificationId, cancellationToken).ConfigureAwait(false);
            if (notification is null) return NotificationsErrors.NotFound(reply.NotificationId);

            var accepted = notification.Accept(reply, Me, time.GetUtcNow());
            return accepted switch
            {
                Ok<NotificationAnswer> => await SavedAsync(notification, accepted, cancellationToken).ConfigureAwait(false),
                Failure => accepted,
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<Result<NotificationAnswer>> HandedOverAsync(Guid notificationId, Result<NotificationAnswer> accepted, CancellationToken cancellationToken)
    {
        // The answer is stored and settled: a delivery that fails past the handler — the store
        // refusing the delivered mark — leaves it waiting for the next start's replay, and the
        // reply is still the accepted one.
        try
        {
            await delivery.DeliverAsync(notificationId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Nothing to undo; the replay hands it over.
        }

        return accepted;
    }

    public Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
        ChangeAsync(notificationId, notification => notification.Acknowledge(Me, time.GetUtcNow()), cancellationToken);

    /// <summary>A viewer's acknowledgement, under the same gate as every reply, so two devices
    /// racing to dismiss one alert are taken in turn: the first settles it, the second finds it
    /// Acknowledged and is taken with nothing stored. There is no answer to hand over.</summary>
    public async Task<Result> AcknowledgeAsync(NotificationReply acknowledgement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(acknowledgement);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var notification = await repository.GetAsync(acknowledgement.NotificationId, cancellationToken).ConfigureAwait(false);
            if (notification is null) return Result.Failure(NotificationsErrors.NotFound(acknowledgement.NotificationId));

            var wasOpen = notification.IsOpen;
            var taken = notification.Acknowledge(acknowledgement, Me, time.GetUtcNow());
            return taken switch
            {
                Ok when wasOpen => await SavedAsync(notification, taken, cancellationToken).ConfigureAwait(false),
                Ok => taken,
                Failure => taken,
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<Result> ChangeAsync(Guid notificationId, Func<Notification, Result> change, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var notification = await repository.GetAsync(notificationId, cancellationToken).ConfigureAwait(false);
            if (notification is null) return Result.Failure(NotificationsErrors.NotFound(notificationId));

            var changed = change(notification);
            return changed switch
            {
                Ok => await SavedAsync(notification, changed, cancellationToken).ConfigureAwait(false),
                Failure => changed,
            };
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Stores <paramref name="notification"/> after a change it accepted, and answers
    /// <paramref name="outcome"/>.</summary>
    private async Task<TOutcome> SavedAsync<TOutcome>(Notification notification, TOutcome outcome, CancellationToken cancellationToken)
    {
        await repository.SaveAsync(notification, cancellationToken).ConfigureAwait(false);
        return outcome;
    }
}
