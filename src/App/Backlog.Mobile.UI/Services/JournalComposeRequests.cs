namespace Backlog.Mobile.UI.Services;

/// <summary>
/// A tap on the Journal widget of the Android home screen, handed from the head to the shell:
/// the layout follows it to the Inbox, with today's journal field focused
/// (.devbook/domain/inbox/features.md#journal-widget). Two taps before the app is drawn still
/// open the composer once.
/// </summary>
public sealed class JournalComposeRequests : LaunchRequests;
