using System.Runtime.CompilerServices;

using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Notifications.Services;

/// <summary>
/// The one place a stored change to a notification is announced, whichever channel made it — a publish, an
/// answer, an acknowledgement, a close, a delivered mark, the startup sweep, the exchange's replies, a clear.
/// <see cref="AnnounceNotificationChange"/> hands it each <see cref="NotificationUpdated"/>; it raises
/// <see cref="Changed"/> once per notification per command, after the commit, marked new when the command
/// published it, with the notification as the command left it.
/// </summary>
/// <remarks>A singleton: the screens subscribe once, and the writers send from scopes of their own and from
/// the root provider. A listener that throws is its own problem: the write is stored already.</remarks>
public sealed class NotificationChangeNotice : INotificationChangeNotice
{
    private readonly ConditionalWeakTable<TrackedAggregates, Dictionary<Guid, Pending>> _pending = new();

    public event EventHandler<NotificationChanged>? Changed;

    /// <summary>Takes one change of the running command: the first for its notification queues the notice
    /// for after the commit, and a later one — the same notification saved again, or read back and saved
    /// once more — only brings the queued notice up to date. Outside any command it raises at once.</summary>
    internal void Take(NotificationUpdated change)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (TrackedAggregates.Current is not { } command)
        {
            Raise(change.Notification, change.Published);
            return;
        }

        var pending = _pending.GetValue(command, _ => []);
        Pending held;
        lock (pending)
        {
            if (pending.TryGetValue(change.NotificationId, out var earlier))
            {
                earlier.Notification = change.Notification;
                earlier.IsNew |= change.Published;
                return;
            }

            held = new Pending(change.Notification, change.Published);
            pending[change.NotificationId] = held;
        }

        UnitOfWork.AfterCommit(() =>
        {
            Notification notification;
            bool isNew;
            lock (pending)
            {
                notification = held.Notification;
                isNew = held.IsNew;
            }

            Raise(notification, isNew);
        });
    }

    /// <summary>Every listener hears every change: one that throws — a screen that fell over — does not keep
    /// the change from the badge, the centre or the Windows notifications after it.</summary>
    private void Raise(Notification notification, bool isNew)
    {
        if (Changed is not { } changed) return;

        var change = new NotificationChanged(NotificationProjections.View(notification), isNew);
        foreach (var listener in changed.GetInvocationList().Cast<EventHandler<NotificationChanged>>())
        {
            try
            {
                listener(this, change);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                // The change is stored; a listener's failure is its own.
            }
        }
    }

    private sealed class Pending(Notification notification, bool isNew)
    {
        public Notification Notification { get; set; } = notification;

        public bool IsNew { get; set; } = isNew;
    }
}

/// <summary>A notification a command stored is announced: <see cref="NotificationUpdated"/> reaches the
/// <see cref="NotificationChangeNotice"/>. Transient, as the notice it hands to is a singleton: the sync loop
/// and the startup pass send from the root provider.</summary>
internal sealed class AnnounceNotificationChange(NotificationChangeNotice notice) : IDomainEventHandler<NotificationUpdated>
{
    public Task<Result> Handle(NotificationUpdated domainEvent, CancellationToken cancellationToken)
    {
        notice.Take(domainEvent);
        return Task.FromResult(Result.Success());
    }
}
