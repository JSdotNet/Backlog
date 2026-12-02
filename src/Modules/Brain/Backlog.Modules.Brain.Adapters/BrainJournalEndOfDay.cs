using Backlog.Modules.Brain.Abstractions;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// The journal's end of day (local ADR 0076 §7): once a day, at the time
/// <see cref="IBrainJournalSchedule"/> holds — 18:00 by default — every open task
/// line up to today goes to the Inbox through <see cref="IBrainJournal"/>.
/// <para>
/// A singleton with a timer of its own rather than a hosted service, because
/// neither desktop head has a generic host to start one (the shape of the backup
/// and change-history workers); each head calls <see cref="Start"/> after
/// <c>Build()</c>. It checks once a minute. A machine that was off or asleep at
/// the time sends at the first check after it, and a day is sent once by this
/// worker; the person's <b>Send to Inbox now</b> is the same send and is never
/// held back by it. Sending twice is harmless: a line is marked sent once its
/// capture exists, and a sent line is never sent again.
/// </para>
/// </summary>
public sealed partial class BrainJournalEndOfDay : IDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly IBrainJournal _journal;
    private readonly IBrainJournalSchedule _schedule;
    private readonly TimeProvider _clock;
    private readonly ILogger<BrainJournalEndOfDay> _logger;
    private ITimer? _timer;
    private DateOnly? _lastSent;
    private int _running;

    public BrainJournalEndOfDay(IBrainJournal journal, IBrainJournalSchedule schedule, TimeProvider? clock = null, ILogger<BrainJournalEndOfDay>? logger = null)
    {
        _journal = journal ?? throw new ArgumentNullException(nameof(journal));
        _schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
        _clock = clock ?? TimeProvider.System;
        _logger = logger ?? NullLogger<BrainJournalEndOfDay>.Instance;
    }

    /// <summary>Starts the minute check. Idempotent.</summary>
    public void Start()
    {
        _timer ??= _clock.CreateTimer(_ => _ = TickAsync(), null, Interval, Interval);
    }

    /// <summary>One check: sends today's open task lines when the send time has come
    /// and this worker has not sent today. Answers whether it sent.</summary>
    public async Task<bool> TickAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return false;
        try
        {
            var now = _clock.GetLocalNow().DateTime;
            var today = DateOnly.FromDateTime(now);
            if (_lastSent == today || TimeOnly.FromDateTime(now) < _schedule.SendAt || !_journal.Available) return false;

            var result = await _journal.SendTasksToInboxAsync(today, cancellationToken).ConfigureAwait(false);
            if (result.Error is { } error)
            {
                // Left unmarked for the day, so the next minute tries again.
                LogSendFailed(error);
                return false;
            }

            _lastSent = today;
            if (result.Sent > 0) LogSent(result.Sent);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            LogSendFailed(exception.Message);
            return false;
        }
        finally
        {
            Volatile.Write(ref _running, 0);
        }
    }

    public void Dispose() => _timer?.Dispose();

    [LoggerMessage(Level = LogLevel.Information, Message = "The journal sent {Count} task lines to the Inbox at the end of the day.")]
    private partial void LogSent(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The journal's end-of-day send did not finish: {Reason}")]
    private partial void LogSendFailed(string reason);
}
