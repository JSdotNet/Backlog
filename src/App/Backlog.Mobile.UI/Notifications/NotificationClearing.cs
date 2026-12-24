namespace Backlog.Mobile.UI.Notifications;

/// <summary>
/// What Clear all does to a set of notifications, by id and by kind: the dialog counts from it,
/// and <see cref="NotificationViewProjection.ClearAsync"/> acts on it alone, so a notification
/// that arrives in between is left as it is. A reply on its way, a settled notification and a
/// question already hidden are in none of the three.
/// </summary>
/// <param name="Alerts">Waiting alerts, to acknowledge through their owner.</param>
/// <param name="Questions">Waiting questions, to hide on this phone.</param>
/// <param name="Stale">Stale cards, to dismiss on this phone.</param>
/// <remarks>Rule: .devbook/domain/notifications/requirements.md#requirement-clear-all-settles-alerts-and-hides-questions</remarks>
public sealed record NotificationClearing(IReadOnlyList<Guid> Alerts, IReadOnlyList<Guid> Questions, IReadOnlyList<Guid> Stale)
{
    /// <summary>How many notifications it clears.</summary>
    public int Total => Alerts.Count + Questions.Count + Stale.Count;

    /// <summary>What clearing <paramref name="notifications"/> would do now.</summary>
    public static NotificationClearing Of(IReadOnlyCollection<PhoneNotification> notifications)
    {
        ArgumentNullException.ThrowIfNull(notifications);

        return new NotificationClearing(
            [.. notifications.Where(notification => notification.CanDismiss).Select(notification => notification.Id)],
            [.. notifications.Where(notification => notification.CanHide).Select(notification => notification.Id)],
            [.. notifications.Where(notification => notification.CanDismissHere).Select(notification => notification.Id)]);
    }
}
