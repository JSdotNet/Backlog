using Backlog.Modules.Inbox.Abstractions;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Inbox.DomainModels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Inbox.Services;

/// <summary>
/// The journal's catch-up on start (local ADR 0076 §7,
/// <c>.devbook/domain/inbox/features.md#journal-on-the-phone</c>): every journal note
/// of the last <see cref="Window"/> days and today is handed to
/// <see cref="IInboxJournalSink"/> once, oldest day first, off the start-up path.
/// <para>
/// A note reaches the sink on each pull that brings it, and a pull brings a note only
/// when the phone changed it. So lines held back while no Brain folder was set, or
/// while an append failed, would otherwise wait for that day's next line from the
/// phone — for a past day, for ever. The sink appends only what the day's file lacks,
/// so handing over a note whose lines all arrived writes nothing.
/// </para>
/// <para>
/// A singleton the host starts, as <see cref="InboxRecordingTranscriptionWorker"/>
/// is; a host with no sink registered has nothing to catch up.
/// </para>
/// </summary>
public sealed partial class InboxJournalCatchUp(
    IServiceProvider services,
    ILogger<InboxJournalCatchUp>? logger = null) : IDisposable
{
    /// <summary>How many days back the catch-up reaches, today not counted. Journal
    /// notes stay for ever, and a phone line taken out of an old day's file would
    /// otherwise come back on every start; a week covers a Brain set late or a
    /// desktop off for a few days.</summary>
    public const int Window = 7;

    private readonly ILogger _logger = logger ?? NullLogger<InboxJournalCatchUp>.Instance;
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();
    private Task? _run;
    private bool _disposed;

    /// <summary>The catch-up, for a test to wait on; null before <see cref="Start"/>.</summary>
    internal Task? Run => _run;

    /// <summary>Starts the catch-up once; later calls do nothing.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _run ??= Task.Run(() => CatchUpAsync(_stop.Token));
        }
    }

    /// <summary>Hands every journal note of the window that is not archived to the
    /// sink, oldest day first. Answers how many were handed over. Never throws but for a
    /// cancellation: a note the sink failed on waits for the next start or pull.</summary>
    public async Task<int> CatchUpAsync(CancellationToken cancellationToken = default)
    {
        if (services.GetService<IInboxJournalSink>() is not { } sink) return 0;

        IReadOnlyList<InboxItem> items;
        try
        {
            items = await services.GetRequiredService<IInboxItemRepository>().ListAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            LogScanFailed(_logger, failure);
            return 0;
        }

        var clock = services.GetService<TimeProvider>() ?? TimeProvider.System;
        var since = DateOnly.FromDateTime(clock.GetLocalNow().DateTime).AddDays(-Window);

        var handed = 0;
        foreach (var item in items
                     .Where(item => item.IsJournal && item.Status is not InboxStatus.Archived && DayOf(item) >= since)
                     .OrderBy(DayOf)
                     .ThenBy(item => item.CapturedAt))
        {
            try
            {
                await sink.DeliverAsync(JournalNoteOf(item), cancellationToken).ConfigureAwait(false);
                handed++;
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                LogNoteFailed(_logger, failure, item.Id);
            }
        }

        return handed;
    }

    /// <summary>The day a journal item holds: its title, <c>yyyy-MM-dd</c>, else the
    /// local day it was captured on.</summary>
    private static DateOnly DayOf(InboxItem item) =>
        DateOnly.TryParseExact(item.Title?.Trim(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day)
            ? day
            : DateOnly.FromDateTime(item.CapturedAt.ToLocalTime().DateTime);

    /// <summary>A journal item as the sink takes it: its day, its lines, and the files
    /// this desktop holds for it — a photo not fetched yet has no path.</summary>
    internal static InboxJournalNote JournalNoteOf(InboxItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        return new InboxJournalNote(item.Id, item.Title, item.BodyMd, item.CapturedAt)
        {
            Files = [.. item.Attachments.Select(attachment => new InboxJournalFile(
                attachment.Name,
                attachment.ContentType,
                attachment.IsDownloaded ? attachment.LocalPath : null))],
        };
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }

        _stop.Cancel();
        _stop.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not list the journal notes to catch up on start.")]
    private static partial void LogScanFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Journal note {NoteId} did not reach the Brain's day file on start; its next pull or the next start tries again.")]
    private static partial void LogNoteFailed(ILogger logger, Exception exception, Guid noteId);
}
