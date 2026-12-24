namespace Backlog.Mobile.UI.Notifications;

/// <summary>
/// The OS tray this phone's pushes are shown in, as far as the app takes entries out of it
/// itself. The Android head draws the tray; a host with none — the browser harness, the tests'
/// shell — gets <see cref="NoNotificationTray"/>.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-a-hidden-question-stays-out-of-the-tray</remarks>
public interface INotificationTray
{
    /// <summary>Takes the entry for <paramref name="notificationId"/> out of the tray, if there is one.</summary>
    void Cancel(Guid notificationId);
}

/// <summary>A host with no OS tray: there is never an entry to take out.</summary>
public sealed class NoNotificationTray : INotificationTray
{
    public void Cancel(Guid notificationId)
    {
    }
}
