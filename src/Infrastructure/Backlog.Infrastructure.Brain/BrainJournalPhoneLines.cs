using System.Globalization;

using Backlog.Modules.Brain.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Infrastructure.Brain;

/// <summary>
/// The phone's journal lines into the Brain's day file (local ADR 0076 §7): the
/// Inbox hands over each journal note it pulls, and every <c>- HH:MM</c> line of it
/// the day's file does not hold yet is appended through
/// <see cref="IBrainJournal.AppendAsync"/> as the phone's, ending <c>#phone</c>.
/// <para>
/// The day's file is the ledger, so a line is appended once however often the note
/// is handed over — every pull, a restart, a second desktop on the same synced
/// Brain. A line counts as held when the file has a phone line with the same time,
/// words, life and task-ness; a task sent since (<c>[&gt;]</c>) still counts as held.
/// Two identical lines in the note need two in the file. The note is never touched:
/// it stays on the phone.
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
            foreach (var line in lines)
            {
                var key = KeyOf(line);
                if (held.TryGetValue(key, out var count) && count > 0)
                {
                    held[key] = count - 1;
                    continue;
                }

                var result = await _journal.AppendAsync(
                    new BrainJournalEntry(
                        day.ToDateTime(line.Time),
                        line.Text,
                        line.Life,
                        IsTask: line.Task is not BrainJournalTask.None,
                        Source: BrainJournalSource.Phone),
                    cancellationToken).ConfigureAwait(false);

                if (result.Error is { } error)
                {
                    // The rest wait for the note's next pull, which reads the file afresh.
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

    /// <summary>What makes two lines the same entry: the time, the words as a line
    /// folds them, the life, and whether it is a task — sent or not.</summary>
    private static (TimeOnly Time, string Text, string? Life, bool IsTask) KeyOf(BrainJournalLine line) =>
        (new TimeOnly(line.Time.Hour, line.Time.Minute),
         string.Join(' ', line.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)),
         line.Life,
         line.Task is not BrainJournalTask.None);

    [LoggerMessage(Level = LogLevel.Information, Message = "Appended {Count} phone journal lines from note {NoteId} to the Brain's day file.")]
    private partial void LogAppended(int count, Guid noteId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Journal note {NoteId} waits: no Brain folder is set or reachable.")]
    private partial void LogNoBrain(Guid noteId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A line of journal note {NoteId} did not reach the Brain's day file: {Reason}")]
    private partial void LogAppendFailed(Guid noteId, string reason);
}
