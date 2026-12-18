// The namespace deliberately does not match the folder, for the reason
// FeedbackReporter.cs beside this file gives.
namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// What a caller wants the Report issue dialog to open with. Both halves are
/// starting text the reader can still edit before anything is filed.
/// </summary>
public sealed record FeedbackReportDraft(string Title, string Details);

/// <summary>
/// The one way to open the Report issue dialog from somewhere other than its
/// own button in the footer's <c>FeedbackReportButton</c>, such as the error screen.
/// </summary>
/// <remarks>
/// A channel, like <c>ToastChannel</c>, so publisher and listener know nothing of each other.
/// Scoped per window (BlazorWebView or circuit), so a request never opens another window's dialog.
/// </remarks>
public sealed class FeedbackReportChannel
{
    /// <summary>Raised on the caller's thread with the draft as it was handed
    /// over. The dialog re-enters the renderer itself.</summary>
    public event Action<FeedbackReportDraft>? Requested;

    public void Request(FeedbackReportDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        Requested?.Invoke(draft);
    }
}
