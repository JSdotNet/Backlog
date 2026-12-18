namespace Backlog.Mobile.UI.Services;

/// <summary>
/// Something another app handed to Backlog: a link, a note, a video.
/// </summary>
/// <remarks>
/// A type because Android sends a share as two loose extras — YouTube puts the title in the
/// subject and the link in the text — and <see cref="Draft"/> decides the one line once.
/// </remarks>
/// <param name="Text">The shared text, trimmed. Usually a link.</param>
/// <param name="Subject">The sending app's title for it, or <c>null</c> when it sent none.</param>
public sealed record SharedContent(string Text, string? Subject)
{
    /// <summary>A share as it arrives: either half may be absent, blank, or padded.</summary>
    public static SharedContent From(string? text, string? subject) =>
        new((text ?? string.Empty).Trim(), string.IsNullOrWhiteSpace(subject) ? null : subject.Trim());

    /// <summary>
    /// A share made through the <b>Journal</b> target: text, a link or a photo for
    /// today's journal note (.devbook/domain/inbox/features.md#share-to-journal).
    /// </summary>
    public static SharedContent ToJournal(string? text, string? subject, PickedFile? photo = null) =>
        From(text, subject) with { Target = ShareTarget.Journal, Photo = photo };

    /// <summary>Which of Backlog's share targets the person picked in the share sheet.</summary>
    public ShareTarget Target { get; init; } = ShareTarget.Capture;

    /// <summary>
    /// The photo shared into the journal, or <c>null</c>. Only the Journal target takes
    /// one: the capture target is offered for text alone.
    /// </summary>
    public PickedFile? Photo { get; init; }

    /// <summary>
    /// The title of the capture this share becomes.
    /// </summary>
    /// <remarks>
    /// The two halves are joined with a space rather than a newline because a
    /// capture title is one line — the inbox row and the quick-capture field
    /// both show it as one — and a newline in it would hide the link or the
    /// title behind it.
    /// </remarks>
    public string Draft
    {
        get
        {
            if (Subject is null) return Text;
            if (Text.Length == 0) return Subject;

            // Some apps put the same words in both extras. Repeating them would
            // read as a mistake the person then has to edit out.
            return string.Equals(Subject, Text, StringComparison.Ordinal) ? Text : $"{Subject} {Text}";
        }
    }

    /// <summary>Whether this share carries nothing a screen could show.</summary>
    public bool IsEmpty => Draft.Length == 0 && Photo is null;
}

/// <summary>Backlog's entries in the phone's share sheet.</summary>
public enum ShareTarget
{
    /// <summary><b>Backlog</b>: the share becomes a capture in the Inbox.</summary>
    Capture,

    /// <summary><b>Journal</b>: the share becomes a line in today's journal note.</summary>
    Journal,
}

/// <summary>
/// Content shared into the app from elsewhere, as the screens see it.
/// </summary>
/// <remarks>
/// Each host registers the implementation it can honour. Buffered, not a plain event: a share
/// launches the Android activity long before the layout starts the subscriber, so
/// <see cref="Subscribe"/> replays the last unconsumed share.
/// </remarks>
public interface ISharedContentReceiver
{
    /// <summary>
    /// Asks to be told about shares, starting with one that is already waiting.
    /// </summary>
    /// <remarks>The callback runs on whichever thread published, so a subscriber marshals to
    /// the renderer before touching state.</remarks>
    /// <param name="onShared">Called once per share, and once immediately when a
    /// payload was buffered before this subscription existed.</param>
    /// <returns>Disposed to stop listening.</returns>
    IDisposable Subscribe(Action<SharedContent> onShared);
}
