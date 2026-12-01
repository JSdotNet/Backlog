namespace Backlog.Mobile.UI.Services;

/// <summary>
/// A tap on something of the Android head's own — a launcher shortcut, a home-screen widget —
/// handed from the head to the shell, which the layout follows to a page. The tap that launched
/// the app arrives before the layout exists, so a request waits here until something subscribes —
/// the shape of <see cref="Notifications.NotificationOpenRequests"/>, and for the same reason.
/// Each kind of tap is a singleton of its own: the head's activity raises it from outside any scope.
/// </summary>
public abstract class LaunchRequests
{
    private readonly Lock _gate = new();
    private readonly List<Action> _subscribers = [];

    private bool _unfollowed;

    /// <summary>Follows the tap now, or as soon as the shell listens.</summary>
    public void Request()
    {
        Action[] listeners;

        lock (_gate)
        {
            listeners = [.. _subscribers];

            // Two taps before the app is drawn are still followed once.
            if (listeners.Length == 0) _unfollowed = true;
        }

        foreach (var listener in listeners) listener();
    }

    /// <summary>Calls <paramref name="onOpen"/> for every request from now on, starting with
    /// one already waiting. Dispose the answer to stop.</summary>
    public IDisposable Subscribe(Action onOpen)
    {
        ArgumentNullException.ThrowIfNull(onOpen);

        bool waiting;

        lock (_gate)
        {
            _subscribers.Add(onOpen);
            waiting = _unfollowed;
            _unfollowed = false;
        }

        if (waiting) onOpen();

        return new Subscription(this, onOpen);
    }

    private void Unsubscribe(Action onOpen)
    {
        lock (_gate) _subscribers.Remove(onOpen);
    }

    private sealed class Subscription(LaunchRequests owner, Action onOpen) : IDisposable
    {
        private Action? _onOpen = onOpen;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _onOpen, null) is { } subscriber) owner.Unsubscribe(subscriber);
        }
    }
}
