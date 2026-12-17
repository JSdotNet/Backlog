using Backlog.Mobile.UI.Outbox;

namespace Backlog.Mobile.UI.Services;

/// <summary>
/// The app came back to the foreground, or the network came back. Either way
/// the outbox tries now and the screen showing a list refreshes it. And the
/// other way: the app is going to the background, where the OS may end it
/// without another word, so a screen holding unsaved words writes them now.
/// </summary>
/// <remarks>Each host reports in its own words (see <see cref="Components.LifecycleBridge"/>),
/// so one resume or pause may be reported twice; the second finds nothing due.</remarks>
public sealed class AppLifecycle(DeviceOutbox outbox)
{
    /// <summary>Raised after the outbox has been told. May be raised off the
    /// render thread.</summary>
    public event Action? Resumed;

    /// <summary>Raised when the app is going to the background. May be raised
    /// off the render thread.</summary>
    public event Action? Paused;

    public void Resume()
    {
        outbox.Resume();
        Resumed?.Invoke();
    }

    public void Pause() => Paused?.Invoke();
}
