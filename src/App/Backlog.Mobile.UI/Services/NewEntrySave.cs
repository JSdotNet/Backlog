using Backlog.Mobile.UI.Notes;
using Backlog.Mobile.UI.Outbox;
using Backlog.Mobile.UI.TalkNotes;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Mobile.UI.Services;

/// <summary>The type a new entry in the phone's editor is saved as, picked by the
/// switch above its text. Named apart from the Work module's <c>EntryType</c>, which
/// the task code beside it imports.</summary>
public enum NewEntryType
{
    Journal,
    Capture,
    Note,
    Meeting
}

/// <summary>
/// Saves a new entry from the phone's editor where its type says
/// (<c>.devbook/domain/inbox/features.md#notes-on-the-phone</c>):
/// <list type="bullet">
/// <item><b>Journal</b>: a <c>- HH:MM text</c> line in today's journal note, its
/// files attached under the line's time (local ADR 0076 §7).</item>
/// <item><b>Capture</b>: an Inbox capture — one entry for words alone, a talk note
/// when files come with them, the one kind that carries files to the Inbox.</item>
/// <item><b>Note</b> and <b>Meeting</b>: a note, or a meeting, with the words as its
/// body.</item>
/// </list>
/// Each is written to the outbox before anything else, so it is kept with or without a
/// network. Blank words save nothing. A write that fails throws, so the page keeps the
/// words and says why; the files it had moved into the outbox folder are let go first.
/// </summary>
public sealed class NewEntrySave(NoteViewProjection notes, DeviceOutbox outbox, TalkNoteComposer composer, TalkNoteFiles files)
{
    /// <summary>Saves <paramref name="text"/> with <paramref name="attachments"/> as a new
    /// entry of <paramref name="type"/>. Answers the id of what was written — today's
    /// journal note, the capture, the note or the meeting — or null for blank words.</summary>
    public async Task<Guid?> SaveAsync(
        NewEntryType type,
        string? text,
        IReadOnlyList<DraftAttachment> attachments,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attachments);
        if (string.IsNullOrWhiteSpace(text)) return null;

        var words = text.Trim();

        return type switch
        {
            NewEntryType.Capture => await CaptureAsync(words, attachments, cancellationToken),
            NewEntryType.Note => await WithPreparedAsync(attachments, async prepared =>
                (await notes.CreateAsync(title: null, words, prepared, cancellationToken)).Id, cancellationToken),
            NewEntryType.Meeting => await WithPreparedAsync(attachments, async prepared =>
                (await notes.CreateMeetingAsync(title: null, words, prepared, cancellationToken)).Id, cancellationToken),
            _ => await WithPreparedAsync(attachments, async prepared =>
                (await notes.AppendJournalLineAsync(day: null, words, life: null, isTask: false, prepared, cancellationToken))?.Id, cancellationToken),
        };
    }

    /// <summary>
    /// Words alone are the phone's quick capture, one outbox entry. With files it is a
    /// talk note, which uploads each file before the capture that names it.
    /// </summary>
    private async Task<Guid?> CaptureAsync(string words, IReadOnlyList<DraftAttachment> attachments, CancellationToken cancellationToken)
    {
        if (attachments.Count == 0)
        {
            var capture = CaptureOutboxKind.Create(words);
            await outbox.EnqueueAsync(CaptureOutboxKind.Token, capture.Id!.Value, CaptureOutboxKind.Write(capture), cancellationToken);
            return capture.Id;
        }

        var draft = new TalkNoteDraft { Title = words };
        draft.Attachments.AddRange(attachments);
        return await composer.SaveAsync(draft, cancellationToken);
    }

    /// <summary>
    /// Moves the files into the outbox folder, since the write names them, then writes.
    /// If the write fails the moved copies are let go before the failure is thrown on:
    /// no entry will ever send them.
    /// </summary>
    private async Task<Guid?> WithPreparedAsync(
        IReadOnlyList<DraftAttachment> attachments,
        Func<IReadOnlyList<AttachmentMetadata>, Task<Guid?>> write,
        CancellationToken cancellationToken)
    {
        var prepared = await composer.PrepareAsync(attachments, sendOriginals: false, cancellationToken);

        try
        {
            return await write(prepared);
        }
        catch
        {
            foreach (var file in prepared) files.Release(file.Id);
            throw;
        }
    }
}
