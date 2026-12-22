namespace Backlog.Modules.Notifications.Contracts;

/// <summary>Where one notification stands, as a publisher that polls reads it; never its content,
/// which the publisher already holds.</summary>
/// <param name="Id">The notification's id.</param>
/// <param name="Source">Who raised it.</param>
/// <param name="Subject">What it is about, or null for an alert about nothing in particular.</param>
/// <param name="Kind">Alert or question.</param>
/// <param name="State">Open, acknowledged, answered or closed.</param>
/// <param name="CloseReason">The reason it was closed with, or null.</param>
/// <param name="Answer">The accepted answer, or null while it has none.</param>
public sealed record NotificationStatus(
    Guid Id,
    NotificationSource Source,
    NotificationSubject? Subject,
    NotificationKind Kind,
    NotificationState State,
    string? CloseReason,
    NotificationAnswer? Answer);
