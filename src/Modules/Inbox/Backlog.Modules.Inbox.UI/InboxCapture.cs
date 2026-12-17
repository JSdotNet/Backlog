namespace Backlog.Modules.Inbox.UI;

/// <summary>
/// What somebody typed into the Inbox's capture field (.devbook/domain/inbox/domain.md#capture-manual), handed to
/// <see cref="InboxDesktopState.CaptureAsync"/>; nothing outside the Inbox sees it.
/// </summary>
/// <param name="Title">Trimmed, never blank: the field files nothing without one.</param>
/// <param name="Notes">Trimmed; empty when nothing was written.</param>
public sealed record InboxCapture(string Title, string Notes);
