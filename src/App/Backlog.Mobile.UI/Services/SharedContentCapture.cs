using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Outbox;
using Backlog.Mobile.UI.TalkNotes;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

using Microsoft.AspNetCore.Components;

namespace Backlog.Mobile.UI.Services;

/// <summary>
/// Turns a share from another app into a capture the moment it arrives, or, when
/// the person shared to the Journal target, into a line in today's journal note.
/// </summary>
/// <remarks>
/// <para>
/// A share is the person saying "keep this" from somewhere else — a YouTube video,
/// a browser tab — and they are usually on their way back there. Leaving it
/// waiting for a Capture press they may never make would lose it, so it goes
/// into the device outbox exactly as a pressed Capture does, and the
/// app lands on the Inbox where the new row is.
/// </para>
/// <para>
/// It lives outside any page because a share can arrive on any tab, and only
/// the Inbox was ever listening: on the Note or Tasks tab the payload sat in the
/// receiver's buffer until the person happened to go back. The layout is the
/// one component that is always mounted, so it starts this once per scope.
/// </para>
/// </remarks>
public sealed class SharedContentCapture : IDisposable
{
    /// <summary>The Inbox tab's address, relative to the base. The app opens on
    /// Today, so a share lands here rather than on the root.</summary>
    private const string InboxRoute = "inbox";

    /// <summary>The Journal tab's address, relative to the base, where a share made
    /// through the Journal target lands on today.</summary>
    private const string JournalRoute = "journal";

    private readonly ISharedContentReceiver _receiver;
    private readonly DeviceOutbox _outbox;
    private readonly NavigationManager _navigation;
    private readonly NoteViewProjection _notes;
    private readonly TalkNoteFiles _files;
    private readonly TalkNoteComposer _composer;

    private Func<Func<Task>, Task>? _dispatch;
    private IDisposable? _subscription;

    public SharedContentCapture(
        ISharedContentReceiver receiver,
        DeviceOutbox outbox,
        NavigationManager navigation,
        NoteViewProjection notes,
        TalkNoteFiles files,
        TalkNoteComposer composer)
    {
        ArgumentNullException.ThrowIfNull(receiver);
        ArgumentNullException.ThrowIfNull(outbox);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(notes);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(composer);

        _receiver = receiver;
        _outbox = outbox;
        _navigation = navigation;
        _notes = notes;
        _files = files;
        _composer = composer;
    }

    /// <summary>
    /// What became of the last share, in words the Inbox shows; <c>null</c> when
    /// there is nothing to say.
    /// </summary>
    public string? Status { get; private set; }

    /// <summary>Raised on the renderer's dispatcher whenever <see cref="Status"/>
    /// changes.</summary>
    public event Action? Changed;

    /// <summary>
    /// Starts listening for shares, beginning with one that is already waiting.
    /// </summary>
    /// <remarks>
    /// The Android receiver publishes on the platform's main thread and the
    /// harness's on the circuit, so every share is handed to
    /// <paramref name="dispatch"/> — the starting component's <c>InvokeAsync</c> —
    /// before it navigates or changes state. A second call is a no-op: two
    /// subscriptions would put every share in the outbox twice.
    /// </remarks>
    /// <param name="dispatch">Runs work on the renderer's dispatcher.</param>
    public void Start(Func<Func<Task>, Task> dispatch)
    {
        ArgumentNullException.ThrowIfNull(dispatch);

        if (_subscription is not null) return;

        _dispatch = dispatch;
        _subscription = _receiver.Subscribe(OnShared);
    }

    /// <summary>Clears the status line, once the person has moved on to a
    /// capture of their own.</summary>
    public void ClearStatus()
    {
        if (Status is null) return;

        Status = null;
        Changed?.Invoke();
    }

    /// <summary>Stops listening. A share that arrives afterwards waits in the
    /// receiver's buffer for the next <see cref="Start"/>.</summary>
    public void Stop()
    {
        _subscription?.Dispose();
        _subscription = null;
        _dispatch = null;
    }

    /// <inheritdoc />
    public void Dispose() => Stop();

    private void OnShared(SharedContent content)
    {
        var dispatch = _dispatch;
        if (dispatch is null) return;

        // Not awaited: the receiver calls back synchronously from the platform
        // thread, which must not wait on the renderer. CaptureAsync reports its
        // own failures as the status, so the task carries nothing to observe.
        _ = dispatch(() => content.Target == ShareTarget.Journal ? JournalAsync(content) : CaptureAsync(content));
    }

    private async Task CaptureAsync(SharedContent content)
    {
        var title = content.Draft;
        if (title.Length == 0) return;

        try
        {
            // The same three calls the Inbox's Capture button makes, so a shared
            // capture is indistinguishable from a typed one once it is queued.
            var capture = CaptureOutboxKind.Create(title);
            await _outbox.EnqueueAsync(CaptureOutboxKind.Token, capture.Id!.Value, CaptureOutboxKind.Write(capture));

            Status = "Captured from another app.";
        }
        catch (Exception ex)
        {
            // The outbox writes to the device before anything else; if that
            // failed, the share is gone unless the person is told, and sharing it
            // again is the way to retry.
            Status = $"Couldn't capture what was shared: {ex.Message}";
        }

        ShowInbox();
        Changed?.Invoke();
    }

    /// <summary>
    /// Lands on the Inbox, where the new row is. The address is replaced rather
    /// than pushed: in the harness the share arrived as <c>?shared=</c>, and an
    /// address left holding it would capture it again on a reload or a Back.
    /// </summary>
    private void ShowInbox() => Show(InboxRoute);

    private void Show(string route)
    {
        if (string.Equals(_navigation.ToBaseRelativePath(_navigation.Uri), route, StringComparison.Ordinal)) return;

        _navigation.NavigateTo(route, replace: true);
    }

    /// <summary>
    /// Writes a share made through the <b>Journal</b> target into today's journal note
    /// (.devbook/domain/inbox/features.md#share-to-journal): its text or link as a
    /// <c>- HH:MM</c> line, through the same write the Journal composer's send makes, so
    /// it is kept on the phone first and syncs when it can. A photo is staged and
    /// attached to the note under the line's time, as a composer photo is; with no words
    /// of its own the line reads the photo's file name. The line carries no life tag and
    /// is no task: the share sheet has no composer to set either.
    /// </summary>
    private async Task JournalAsync(SharedContent content)
    {
        DraftAttachment? staged = null;
        AttachmentMetadata? prepared = null;

        try
        {
            if (content.Photo is { } photo)
            {
                staged = await _files.StageAsync(photo, alreadyOnStrip: 0);

                if (!staged.IsPicture || staged.Refusal is not null)
                {
                    var why = staged.Refusal ?? $"{photo.Name} is not a photo.";
                    TalkNoteFiles.Discard(staged);
                    staged = null;
                    Fail($"Couldn't add what was shared to the journal: {why}");
                    return;
                }

                prepared = await _composer.PrepareAsync(staged, sendOriginals: false);
                staged = null;
            }

            var words = content.Draft.Length > 0 ? content.Draft : content.Photo?.Name;
            // day: null is today: a share always lands on today, whichever day the Journal shows.
            if (await _notes.AppendJournalLineAsync(day: null, words, life: null, isTask: false, prepared is null ? null : [prepared]) is null)
            {
                Release(prepared);
                return;
            }

            Status = null;
            Show(JournalRoute);
            Changed?.Invoke();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The photo was staged, or already moved into the outbox folder to be sent:
            // either copy is let go, since no line names it.
            if (staged is not null) TalkNoteFiles.Discard(staged);
            Release(prepared);
            Fail($"Couldn't add what was shared to the journal: {ex.Message}");
        }
    }

    /// <summary>Deletes a photo's copy from the outbox folder once no line will send it.</summary>
    private void Release(AttachmentMetadata? prepared)
    {
        if (prepared is not null) _files.Release(prepared.Id);
    }

    /// <summary>A journal share that could not be kept says why on the Inbox, where a
    /// share's status is shown; sharing it again is the way to retry.</summary>
    private void Fail(string status)
    {
        Status = status;
        ShowInbox();
        Changed?.Invoke();
    }
}
