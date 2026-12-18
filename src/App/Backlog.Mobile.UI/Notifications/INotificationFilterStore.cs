namespace Backlog.Mobile.UI.Notifications;

/// <summary>
/// The From and Repository choices of the phone's Notifications screen, kept on this device and
/// never synced. The Android head keeps them in the app's preferences; the browser harness and
/// the tests for the life of the process.
/// </summary>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-the-phone-remembers-its-filters-until-the-person-clears-them</remarks>
public interface INotificationFilterStore
{
    /// <summary>The choices last made; <see cref="NotificationFilter.None"/> until one is.</summary>
    NotificationFilter Current { get; set; }
}

/// <summary><see cref="INotificationFilterStore"/> for as long as the process: the browser
/// harness's and the tests'.</summary>
public sealed class InMemoryNotificationFilterStore : INotificationFilterStore
{
    private NotificationFilter _current = NotificationFilter.None;

    /// <inheritdoc />
    public NotificationFilter Current
    {
        get => Volatile.Read(ref _current);
        set => Volatile.Write(ref _current, value ?? NotificationFilter.None);
    }
}
