// The namespace deliberately does not match the folder, for the reason FeedbackReporter.cs gives.
namespace Backlog.Desktop.UI.Shell;

/// <summary>A compressed screenshot the app captured or read off the clipboard for a feedback
/// report, as <c>backlogCaptureScreenshot</c> and <c>backlogReadClipboardImage</c> in
/// <c>app.js</c> return it: a <c>data:</c> URL and what it holds.</summary>
public sealed record FeedbackScreenshot(
    string DataUrl,
    string MediaType,
    int Width,
    int Height,
    long SizeBytes);
