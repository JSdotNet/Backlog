using System.Globalization;

using Backlog.Modules.Brain.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// The phone's journal lines into the Brain's day file (local ADR 0076 §7): the
/// Inbox hands over each journal note it pulls, and every <c>- HH:MM</c> line of it
/// the day's file does not hold yet is appended through
/// <see cref="IBrainJournal.AppendAsync"/> as the phone's, ending <c>#phone</c>.
/// <para>
/// The day's file is the ledger, so a line is appended once however often the note
/// is handed over — every pull, a restart, a second desktop on the same synced
/// Brain. A line is told by its minute and its place among the note's lines of that
/// minute: the note's second line at 09:12 is held when the file has two phone lines
/// at 09:12, whatever their words. So a line reworded on the phone after it arrived,
/// or a <c>#phone</c> line the person edited in the file — its words, its life, its
/// task mark, a task sent since (<c>[&gt;]</c>) — is not appended again: the file is
/// append-only and keeps what arrived first. A phone line taken out of the file, or
/// moved to another minute, arrives again. The note is never touched: it stays on
/// the phone.
/// </para>
/// <para>
/// A photo the phone sent with a line is attached to the note under the line's
/// time, <c>HH-mm &lt;file&gt;</c>. The first new line of that minute takes it: the
/// journal copies it into the month's <c>att/</c> folder and ends the line with an
/// image link, and never links the same photo twice in a day. A photo that reaches
/// the desktop only after its line was appended stays on the note: the file is
/// append-only, so the line is not rewritten.
/// </para>
/// </summary>
public sealed partial class BrainJournalPhoneLines : IInboxJournalSink, IDisposable
{
    private readonly IBrainJournal _journal;
    private readonly ILogger<BrainJournalPhoneLines> _logger;

    /// <summary>One delivery at a time, so two pulls of the same day cannot both read
    /// the file before either appends and write a line twice.</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    public BrainJournalPhoneLines(IBrainJournal journal, ILogger<BrainJournalPhoneLines>? logger = null)
    {
        _journal = journal ?? throw new ArgumentNullException(nameof(journal));
        _logger = logger ?? NullLogger<BrainJournalPhoneLines>.Instance;
    }

    /// <summary>The day a journal note holds: its title, <c>yyyy-MM-dd</c>, as the phone
    /// names it, else the local day it was created on.</summary>
    public static DateOnly DayOf(InboxJournalNote note)
    {
        ArgumentNullException.ThrowIfNull(note);

        return DateOnly.TryParseExact(note.Title?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : DateOnly.FromDateTime(note.CapturedAt.ToLocalTime().DateTime);
    }

    public async Task DeliverAsync(InboxJournalNote note, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(note);

        // A stamp with no words is no entry: the appender would refuse it.
        var lines = BrainJournalText.Parse(note.BodyMd).Where(line => line.Text.Length > 0).ToList();
        if (lines.Count == 0) return;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_journal.Available)
            {
                LogNoBrain(note.Id);
                return;
            }

            var day = DayOf(note);
            var held = _journal.ReadDay(day).Lines
                .Where(line => line.Source is BrainJournalSource.Phone)
                .GroupBy(KeyOf)
                .ToDictionary(group => group.Key, group => group.Count());

            var appended = 0;
            var offered = new HashSet<InboxJournalFile>();
            foreach (var line in lines)
            {
                var key = KeyOf(line);
                if (held.TryGetValue(key, out var count) && count > 0)
                {
                    held[key] = count - 1;
                    continue;
                }

                // The photos sent at this line's time go with the first new line of that
                // minute; the journal links each one the day does not link yet.
                var photos = PhotosAt(note.Files, line.Time).Where(offered.Add).ToList();

                var result = await _journal.AppendAsync(
                    new BrainJournalEntry(
                        day.ToDateTime(line.Time),
                        line.Text,
                        line.Life,
                        IsTask: line.Task is not BrainJournalTask.None,
                        Source: BrainJournalSource.Phone)
                    {
                        Photos = [.. photos.Select(photo => new BrainJournalPhoto(photo.LocalPath!, ExtensionOf(photo)))],
                    },
                    cancellationToken).ConfigureAwait(false);

                if (result.Error is { } error)
                {
                    // The rest wait for the note's next pull or the next start's catch-up,
                    // either of which reads the file afresh.
                    LogAppendFailed(note.Id, error);
                    return;
                }

                if (result.Written) appended++;
            }

            if (appended > 0) LogAppended(appended, note.Id);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// The photos of a journal note sent with a line at <paramref name="time"/>: the
    /// files on this machine whose type is an image and whose name starts with that
    /// time as the phone names it, <c>HH-mm </c>. A file not fetched yet, or one that
    /// is no photo, is none.
    /// </summary>
    public static IEnumerable<InboxJournalFile> PhotosAt(IEnumerable<InboxJournalFile> files, TimeOnly time)
    {
        ArgumentNullException.ThrowIfNull(files);

        var prefix = time.ToString("HH-mm", CultureInfo.InvariantCulture) + " ";
        return files
            .Where(file => file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                           && file.Name.StartsWith(prefix, StringComparison.Ordinal)
                           && !string.IsNullOrEmpty(file.LocalPath)
                           && File.Exists(file.LocalPath))
            .OrderBy(file => file.Name, StringComparer.Ordinal);
    }

    /// <summary>The extension a photo's copy takes: its name's, else its file's,
    /// else what its type says.</summary>
    private static string ExtensionOf(InboxJournalFile photo)
    {
        var extension = Path.GetExtension(photo.Name);
        if (string.IsNullOrEmpty(extension)) extension = Path.GetExtension(photo.LocalPath);
        if (!string.IsNullOrEmpty(extension)) return extension;

        return photo.ContentType.ToLowerInvariant() switch
        {
            "image/png" => ".png",
            "image/gif" => ".gif",
            "image/webp" => ".webp",
            "image/heic" => ".heic",
            _ => ".jpg",
        };
    }

    /// <summary>What a line is told by: its minute. Its words, life and task mark are
    /// left out, because either side may change them after the line arrived — the
    /// phone by an edit, the person in the file — and neither is a new line.</summary>
    private static TimeOnly KeyOf(BrainJournalLine line) => new(line.Time.Hour, line.Time.Minute);

    [LoggerMessage(Level = LogLevel.Information, Message = "Appended {Count} phone journal lines from note {NoteId} to the Brain's day file.")]
    private partial void LogAppended(int count, Guid noteId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Journal note {NoteId} waits: no Brain folder is set or reachable.")]
    private partial void LogNoBrain(Guid noteId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A line of journal note {NoteId} did not reach the Brain's day file: {Reason}")]
    private partial void LogAppendFailed(Guid noteId, string reason);
}
