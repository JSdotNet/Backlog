using Backlog.Modules.Notifications.Abstractions;

namespace Backlog.Modules.Notifications.DomainModels;

/// <summary>
/// What is wrong with a draft's origin, actions or screenshots, if anything: the reasons
/// <see cref="Rules.NotificationRules"/> judges by and <see cref="Notification.Publish"/> refuses
/// with, each the first problem found, coded with the id of the rule it breaks (local ADR 0079
/// §3); the edges publish it as <c>notification.origin_invalid</c>,
/// <c>notification.action_invalid</c>, <c>notification.image_invalid</c> or
/// <c>notification.content_too_long</c>.
/// </summary>
internal static class NotificationContent
{
    /// <summary>
    /// Why <paramref name="origin"/> is refused, or null: one without a system, a part that runs
    /// over a line or past its bound, or a link that is not an absolute <c>http</c> or
    /// <c>https</c> address.
    /// </summary>
    public static Error? OriginProblem(NotificationOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(origin);

        var system = origin.System?.Trim() ?? string.Empty;
        if (system.Length == 0) return NotificationsErrors.OriginInvalid("An origin names the system that raised it.");

        var parts = new (string Field, string? Text, int Limit)[]
        {
            ("origin's system", system, NotificationOrigin.MaxSystemLength),
            ("origin's place", origin.Place, NotificationOrigin.MaxPlaceLength),
            ("origin's asked-by", origin.AskedBy, NotificationOrigin.MaxAskedByLength),
            ("origin's via", origin.Via, NotificationOrigin.MaxViaLength)
        };

        foreach (var (field, text, limit) in parts)
        {
            var trimmed = text?.Trim() ?? string.Empty;
            if (!NotificationText.IsOneLine(trimmed))
                return NotificationsErrors.OriginInvalid($"The {field} is one line.");
            if (trimmed.Length > limit) return NotificationsErrors.ContentTooLong(field, limit, "characters", NotificationRuleIds.OriginStaysWithinBounds);
        }

        if (!string.IsNullOrWhiteSpace(origin.OpenLink) && !NotificationOrigin.IsOpenLink(origin.OpenLink))
            return NotificationsErrors.OriginInvalid("An origin's link is an absolute http or https address.");

        return null;
    }

    /// <summary>
    /// Why <paramref name="actions"/> are refused on a notification of <paramref name="kind"/>, or
    /// null: any action on a question, more than <see cref="NotificationAction.MaxActions"/>, a
    /// blank or multi-line label, a label past its bound, or a link that is not a
    /// <c>backlog://window/…</c> link.
    /// </summary>
    public static Error? ActionsProblem(IReadOnlyList<NotificationAction> actions, NotificationKind kind)
    {
        ArgumentNullException.ThrowIfNull(actions);

        if (actions.Count == 0) return null;

        if (kind != NotificationKind.Alert) return NotificationsErrors.ActionInvalid("Only an alert offers actions; a question's answers are its controls.");
        if (actions.Count > NotificationAction.MaxActions)
            return NotificationsErrors.ActionInvalid($"An alert offers at most {NotificationAction.MaxActions} actions.");

        foreach (var action in actions)
        {
            var label = action?.Label?.Trim() ?? string.Empty;
            if (label.Length == 0 || !NotificationText.IsOneLine(label))
                return NotificationsErrors.ActionInvalid("An action's label is one line of text.");
            if (label.Length > NotificationAction.MaxLabelLength)
                return NotificationsErrors.ContentTooLong("action's label", NotificationAction.MaxLabelLength, "characters", NotificationRuleIds.OnlyAnAlertCarriesActions);
            if (!NotificationAction.IsActionLink(action!.Link))
                return NotificationsErrors.ActionInvalid("An action's link is a backlog://window/ link.");
        }

        return null;
    }

    /// <summary>
    /// Why <paramref name="images"/> are refused, or null: more than
    /// <see cref="NotificationImage.MaxImages"/>, a missing one, a name that is not allowed
    /// (<see cref="NotificationImage.IsAllowedName"/>), a type off
    /// <see cref="NotificationImage.ContentTypes"/>, an empty file or one over
    /// <see cref="NotificationImage.MaxBytes"/>, or a path that is not fully qualified. The file
    /// itself is not looked at: publishing reads nothing.
    /// </summary>
    public static Error? ImagesProblem(IReadOnlyList<NotificationImage> images)
    {
        ArgumentNullException.ThrowIfNull(images);

        if (images.Count > NotificationImage.MaxImages)
            return Screenshots($"A notification opens with at most {NotificationImage.MaxImages} screenshots.");

        foreach (var image in images)
        {
            if (image is null) return Screenshots("A screenshot is named.");

            if (!NotificationImage.IsAllowedName(image.Name))
                return Screenshots($"A screenshot's name is one line of 1 to {NotificationImage.MaxNameLength} characters.");
            if (!NotificationImage.IsAllowedType(image.ContentType))
                return Screenshots("A screenshot is a png, jpeg or webp.");
            if (image.SizeBytes is <= 0 or > NotificationImage.MaxBytes)
                return Screenshots("A screenshot weighs at most 5 MB.");
            if (string.IsNullOrWhiteSpace(image.Path) || !System.IO.Path.IsPathFullyQualified(image.Path))
                return Screenshots("A screenshot names the file it is by its full path.");
        }

        return null;
    }

    private static Error Screenshots(string reason) => NotificationsErrors.ImageInvalid(reason, NotificationRuleIds.AtMostSixScreenshots);
}
