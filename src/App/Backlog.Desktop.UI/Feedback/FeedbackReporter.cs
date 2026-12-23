using Backlog.Modules.Repositories.Contracts.Services;

// The namespace deliberately does not match the folder, for the reason
// Settings.razor sets out in src/App/Backlog.Desktop.UI/Settings: a sibling
// namespace under Backlog.Desktop.UI shadows same-named types for everything
// beneath it, and the Shell's published namespace is what the tests import.
namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// Turns an in-app bug report into an issue on this app's own repository.
/// </summary>
/// <remarks>
/// App chrome, so the Shell's and not the GitHub adapter's: it hard-codes this product's
/// repository and report format, which a cross-cutting adapter must not know. It files through
/// Repositories' <see cref="IIssueFiling"/>, so it names no GitHub type (local ADR 0085 §5).
/// </remarks>
/// <param name="time">The clock the screenshot's file name is stamped from (app-defaults
/// ADR 0007); optional because the tests build the reporter directly in many places.</param>
public sealed class FeedbackReporter(IIssueFiling issues, TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    private const string FeedbackOwner = "JSdotNet";
    private const string FeedbackRepository = "Backlog";

    // A dedicated branch rather than the default branch: a screenshot is
    // evidence for an issue, not a change worth reviewing, and committing it
    // straight onto the default branch would either fight branch protection or
    // put binary noise directly into the branch other work builds on.
    private const string ScreenshotBranch = "feedback-screenshots";

    /// <summary>Creates an issue on this app's repository from an in-app
    /// feedback report. A screenshot, if there is one, is committed to the
    /// repository first — GitHub's markdown sanitizer strips a screenshot
    /// embedded as a <c>data:</c> URL straight in the issue body, so the only
    /// way to make it actually render is to link a real hosted file.</summary>
    /// <param name="screenshotError">Why no screenshot is attached, as a whole
    /// sentence. The caller writes it, not this class: only the caller knows
    /// which origin failed, and a capture, a clipboard read and an upload are
    /// three different sentences. Anything passed here reaches the issue body
    /// verbatim.</param>
    public async Task<FiledIssue> ReportAsync(
        string title,
        string? details,
        FeedbackScreenshot? screenshot,
        string? screenshotError = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new IssueFilingException("A feedback report needs a short title.");
        }

        string? screenshotUrl = null;

        if (screenshot is not null)
        {
            try
            {
                screenshotUrl = await issues.UploadFileAsync(
                    FeedbackOwner,
                    FeedbackRepository,
                    ScreenshotPath(screenshot.MediaType),
                    ScreenshotBranch,
                    DecodeDataUrl(screenshot.DataUrl),
                    $"Add feedback screenshot for \"{title.Trim()}\"",
                    cancellationToken);
            }
            catch (IssueFilingException ex)
            {
                screenshot = null;
                screenshotError = $"Screenshot upload failed: {ex.Message}";
            }
        }

        return await issues.CreateIssueAsync(
            FeedbackOwner,
            FeedbackRepository,
            BuildFeedbackTitle(title),
            BuildFeedbackBody(details, screenshot, screenshotUrl, screenshotError),
            cancellationToken: cancellationToken);
    }

    internal static string BuildFeedbackTitle(string title) => $"[Feedback][Desktop app] {title.Trim()}";

    internal static string BuildFeedbackBody(string? details, FeedbackScreenshot? screenshot, string? screenshotUrl, string? screenshotError) =>
        $"""
        ## Report

        {(string.IsNullOrWhiteSpace(details) ? "_No details provided._" : details.Trim())}

        ## Screenshot

        {BuildScreenshotSection(screenshot, screenshotUrl, screenshotError)}
        """;

    private static string BuildScreenshotSection(FeedbackScreenshot? screenshot, string? screenshotUrl, string? screenshotError)
    {
        if (screenshot is null || string.IsNullOrWhiteSpace(screenshotUrl))
        {
            // The failure is printed in the words its origin reported it in: a
            // capture, a clipboard read and an upload each say their own sentence.
            return string.IsNullOrWhiteSpace(screenshotError)
                ? "No screenshot was attached."
                : screenshotError.Trim();
        }

        // "Attached" rather than "Captured": nothing here can tell a pasted image
        // from a captured one — the screenshot carries no origin — so the line
        // says only what is true of both.
        return $"""
        Attached from the app as {screenshot.MediaType}, {screenshot.Width} x {screenshot.Height}, {screenshot.SizeBytes} bytes.

        ![Screenshot]({screenshotUrl})
        """;
    }

    private string ScreenshotPath(string mediaType) =>
        $"feedback-screenshots/{_time.GetUtcNow():yyyyMMdd-HHmmss}-{Guid.NewGuid():N}{ExtensionFor(mediaType)}";

    /// <summary>The extension for the media type the reader reports; a file committed under
    /// the wrong extension is served under the wrong type and its embed does not render.</summary>
    /// <remarks>
    /// <c>app.js</c> re-encodes to <c>image/jpeg</c> or <c>image/webp</c> today; the other arms
    /// keep this right if that changes, and the tests pin all four.
    /// </remarks>
    private static string ExtensionFor(string mediaType) => mediaType?.Trim().ToLowerInvariant() switch
    {
        "image/png" => ".png",
        "image/webp" => ".webp",
        "image/gif" => ".gif",
        // JPEG included: it is what the capture path produces, and it is the
        // fallback the reader re-encodes an unknown type into.
        _ => ".jpg"
    };

    /// <summary>The bytes behind a <c>data:image/...;base64,...</c> URL — the
    /// shape <c>backlogCaptureScreenshot</c> and <c>backlogReadClipboardImage</c>
    /// in <c>app.js</c> both always return.</summary>
    private static byte[] DecodeDataUrl(string dataUrl)
    {
        var comma = dataUrl.IndexOf(',');
        if (comma < 0)
        {
            throw new IssueFilingException("The captured screenshot wasn't a data URL.");
        }

        return Convert.FromBase64String(dataUrl[(comma + 1)..]);
    }
}
