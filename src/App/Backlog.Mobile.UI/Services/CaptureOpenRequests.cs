namespace Backlog.Mobile.UI.Services;

/// <summary>
/// A tap on the Capture shortcut of the Android launcher icon, handed from the head to the shell:
/// the layout follows it to the capture sheet over the Inbox. Two taps before the app is drawn
/// still open one sheet.
/// </summary>
public sealed class CaptureOpenRequests : LaunchRequests;
