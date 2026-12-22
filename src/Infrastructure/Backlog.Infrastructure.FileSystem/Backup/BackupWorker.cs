using Backlog.Infrastructure.GitHub;
using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.SharedKernel.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Infrastructure.FileSystem;

/// <summary>
/// Backs the backlog up to its GitHub repository on the schedule the workspace
/// settings hold, and on demand: one consistent copy of <c>backlog.db</c>, and
/// nothing beside it, committed to <see cref="RepositoryPath"/>; one-way only.
/// The timer is a one-shot re-armed after every run, because a schedule is a
/// time of day rather than a period.
/// </summary>
/// <remarks>Decision: local ADR 0086 §14</remarks>
public sealed partial class BackupWorker : IStorageBackup, IDisposable
{
    /// <summary>Where the backup lands in the repository. A folder of its own
    /// rather than the root, so a repository somebody also keeps notes in gets
    /// one folder from this app and not a database file beside their README.</summary>
    public const string RepositoryPath = IStorageBackup.RepositoryPath;

    /// <summary>
    /// How long after arming a backup the schedule already owes is taken. Not at
    /// once: a start is still opening the database, and a person who just set a
    /// time that has passed gets a moment to change it again.
    /// </summary>
    internal static readonly TimeSpan CatchUpDelay = TimeSpan.FromSeconds(20);

    /// <summary>A margin on every timer, so a tick that lands a few milliseconds
    /// before its slot — which timers do — still finds the slot behind it when
    /// it re-arms, rather than in front of it and due again at once.</summary>
    private static readonly TimeSpan TimerMargin = TimeSpan.FromSeconds(1);

    /// <summary>What a person is told when a run failed in a way nobody planned
    /// for. The exception's own message goes to the log, for the reason
    /// <c>TaskSyncWorker.UnexpectedFailure</c> gives.</summary>
    public const string UnexpectedFailure = "The backup could not be made. Try again in a moment.";

    /// <summary>Guards <see cref="_timer"/> and <see cref="_disposed"/> together,
    /// so a settings change on one thread cannot arm a timer after the screen
    /// disposed the worker on another.</summary>
    private readonly Lock _gate = new();

    private readonly WorkspaceSettingsStore _settings;
    private readonly IGitHubClient _gitHub;
    private readonly IBackupStateStore _state;
    private readonly TimeProvider _time;
    private readonly ILogger _log;

    private readonly CancellationTokenSource _lifetime = new();

    private ITimer? _timer;
    private bool _disposed;

    /// <summary>Zero or one; also what <see cref="IsRunning"/> reports.</summary>
    private int _runInFlight;

    public BackupWorker(
        WorkspaceSettingsStore settings,
        IGitHubClient gitHub,
        IBackupStateStore state,
        TimeProvider time,
        ILogger<BackupWorker>? log = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(gitHub);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(time);

        _settings = settings;
        _gitHub = gitHub;
        _state = state;
        _time = time;
        _log = log ?? NullLogger<BackupWorker>.Instance;

        // The repository and the schedule can both move while the app is
        // running, and each moving is somebody watching to see whether it took.
        _settings.BackupChanged += OnScheduleChanged;

        Arm();
    }

    /// <summary>Raised at both ends of a run, whether it succeeded or failed,
    /// and whenever the next due time moves, so a screen showing
    /// <see cref="Last"/> or <see cref="NextDue"/> can redraw. The raise that
    /// ends a run comes after the schedule was re-armed, so it already carries
    /// the next due time. Arrives on a thread-pool thread: a renderer
    /// subscribing to it has to marshal.</summary>
    public event Action? Changed;

    /// <summary>What the last attempt did.</summary>
    public BackupState Last => _state.Current;

    /// <summary>When the next scheduled backup is due, in local time, or null
    /// while nothing is scheduled or nothing is configured to back up to.</summary>
    public DateTimeOffset? NextDue { get; private set; }

    /// <summary>True while a run is in flight, for a button to show busy.</summary>
    public bool IsRunning => Volatile.Read(ref _runInFlight) == 1;

    /// <summary>Where the last result is kept, for a settings screen to show.</summary>
    public string StorePath => _state.StorePath;

    /// <summary>Whether there is a repository to back up to. The button is
    /// offered only when there is; the schedule waits for one.</summary>
    public bool IsConfigured => _settings.RootRepository is not null;

    /// <summary>
    /// Runs a backup now, and returns before it has done anything; never blocks
    /// and never throws. What happened arrives through <see cref="Changed"/>. A
    /// request while a run is in flight does nothing, and the schedule is
    /// re-armed when it ends, so a slot it settled is not owed.
    /// </summary>
    public void RequestBackup() => _ = RequestBackupAsync();

    /// <summary>What <see cref="RequestBackup"/> discards. Internal so a test
    /// can wait for the dispatch the button deliberately does not.</summary>
    internal Task RequestBackupAsync()
    {
        lock (_gate)
        {
            if (_disposed) return Task.CompletedTask;
        }

        return Task.Run(RunGuardedAsync, CancellationToken.None);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;

            _disposed = true;
            _timer?.Dispose();
            _timer = null;
        }

        _settings.BackupChanged -= OnScheduleChanged;

        _lifetime.Cancel();
        _lifetime.Dispose();
    }

    private void OnScheduleChanged() => ArmAndRaise();

    private void ArmAndRaise()
    {
        Arm();
        Changed?.Invoke();
    }

    /// <summary>
    /// Brings the timer into line with the settings: one shot at the next slot,
    /// or at <see cref="CatchUpDelay"/> from now when a slot has gone by since
    /// the last attempt, or nothing while there is no repository or no
    /// schedule. Re-armed after every run and after every settings change, so
    /// a schedule moved to an earlier time today fires today.
    /// </summary>
    private void Arm()
    {
        lock (_gate)
        {
            if (_disposed) return;

            _timer?.Dispose();
            _timer = null;
            NextDue = null;

            var schedule = _settings.BackupSchedule;
            if (_settings.RootRepository is null || !schedule.IsScheduled) return;

            // Owed when a slot went by after the last attempt. A machine that
            // has never attempted owes nothing: every slot there has ever been
            // is behind it, and taking one twenty seconds after the schedule is
            // first set would be a backup nobody asked for — the button is what
            // asks for one now.
            var now = _time.GetLocalNow();
            var lastSlot = schedule.LastSlotAtOrBefore(now);
            var owed = lastSlot is { } slot && _state.Current.AttemptedAt is { } attempted && attempted < slot;

            var due = owed ? now + CatchUpDelay : schedule.NextSlotAfter(now);
            if (due is not { } at) return;

            NextDue = at;

            // TimeProvider.CreateTimer rather than System.Threading.Timer, for
            // the reason TaskSyncWorker gives: a real timer is driven by the
            // machine's clock and nothing in a test can move it.
            _timer = _time.CreateTimer(
                _ => OnDue(),
                state: null,
                at - now + TimerMargin,
                Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>A tick, which must not throw: it runs on a thread-pool thread
    /// with nobody to hand a failure to. The run itself catches everything it
    /// can name; this is for the rest.</summary>
    private async void OnDue()
    {
        try
        {
            // The timer is one-shot and this tick spent it, so a tick that
            // started no run arms the next one itself.
            if (!await RunGuardedAsync().ConfigureAwait(false)) ArmAndRaise();
        }
        catch (Exception ex)
        {
            ScheduledBackupThrew(_log, ex);

            // Without a raise: a subscriber may be what threw.
            Arm();
        }
    }

    /// <summary>Runs a backup unless there is nowhere to put it or one is in
    /// flight, and answers whether it ran. A run re-arms the schedule before it
    /// raises its end, so that raise already shows the next due time.</summary>
    private async Task<bool> RunGuardedAsync()
    {
        var repository = _settings.RootRepository;
        if (repository is null) return false;

        if (Interlocked.CompareExchange(ref _runInFlight, 1, 0) != 0) return false;

        var previous = _state.Current;
        var now = _time.GetUtcNow();

        // Kept from the copy on, so a refusal still reports the size of the file it
        // refused — the figure the Backup card's warning reads.
        long? copied = null;

        try
        {
            // After the guard, never before it: a raise from a run that turned out
            // not to be starting would put a screen into a busy state nothing was
            // going to bring it out of. Inside the try, so a subscriber that throws
            // fails this run rather than leaving it in flight for good.
            Changed?.Invoke();

            var bytes = await CopyDatabaseAsync(_lifetime.Token).ConfigureAwait(false);
            if (bytes is null)
            {
                _state.Save(previous with { AttemptedAt = now, Error = "There is no backlog database to back up yet." });
                return true;
            }

            copied = bytes.LongLength;

            var message = $"Back up the backlog from {Environment.MachineName} ({_time.GetLocalNow():yyyy-MM-dd HH:mm})";
            var committed = await _gitHub.CommitFileAsync(repository, RepositoryPath, bytes, message, _lifetime.Token)
                .ConfigureAwait(false);

            _state.Save(new BackupState(now, now, committed.Committed, Error: null)
            {
                DailyCopies = committed.Committed && !SameLocalDay(previous.LastCopyAt, now)
                    ? previous.DailyCopies + 1
                    : previous.DailyCopies,
                LastCopyAt = committed.Committed ? now : previous.LastCopyAt,
                LastCopyBytes = copied
            });
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The window closed mid-upload. Nothing failed, and there is nobody
            // left to tell about it.
        }
        catch (Exception ex) when (ex is GitHubException or GitHubNotConfiguredException or IOException
                                   or UnauthorizedAccessException or SqliteException)
        {
            // Every failure the run planned for answers with its own sentence:
            // GitHub's words for a token it refused or a missing repository, the
            // disk's for a folder that would not take the copy. Logged at
            // information, for the reason TaskSyncWorker gives: a laptop with
            // no network is the ordinary failure, and an error per slot for it
            // would drown the log.
            BackupDidNotComplete(_log, ex.Message);
            _state.Save(previous with { AttemptedAt = now, Error = ex.Message, LastCopyBytes = copied ?? previous.LastCopyBytes });
        }
        catch (Exception ex)
        {
            BackupThrew(_log, ex);
            _state.Save(previous with { AttemptedAt = now, Error = UnexpectedFailure, LastCopyBytes = copied ?? previous.LastCopyBytes });
        }
        finally
        {
            // Armed while still in flight: a tick of the replaced timer landing in
            // between is turned away and re-arms itself, rather than starting a
            // second run for a slot this one just settled.
            try
            {
                Arm();
            }
            finally
            {
                Volatile.Write(ref _runInFlight, 0);
            }

            Changed?.Invoke();
        }

        return true;
    }

    /// <summary>Whether <paramref name="earlier"/> fell on the same day as
    /// <paramref name="now"/> on this machine's calendar — the person's day, not
    /// UTC's, because a daily copy is one per day as they live it.</summary>
    private bool SameLocalDay(DateTimeOffset? earlier, DateTimeOffset now) =>
        earlier is { } then
        && TimeZoneInfo.ConvertTime(then, _time.LocalTimeZone).Date
            == TimeZoneInfo.ConvertTime(now, _time.LocalTimeZone).Date;

    /// <summary>
    /// One consistent copy of the database, as bytes, or null when there is no
    /// database yet; taken through the backup API into a temporary file, never a
    /// raw read, which in WAL mode misses the newest writes. The temporary file is
    /// deleted, or left for the operating system when it cannot be.
    /// </summary>
    /// <remarks>Decision: local ADR 0086 §14</remarks>
    private async Task<byte[]?> CopyDatabaseAsync(CancellationToken cancellationToken)
    {
        var source = _settings.DatabasePath;
        if (!File.Exists(source)) return null;

        var copy = Path.Combine(Path.GetTempPath(), $"backlog-backup-{Guid.NewGuid():N}.db");

        try
        {
            SqliteDatabaseFile.CopyTo(source, copy);
            await SqliteChangeHistory.ClearCopyAsync(copy, cancellationToken).ConfigureAwait(false);
            return await File.ReadAllBytesAsync(copy, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            foreach (var file in new[] { copy, copy + "-wal", copy + "-shm" })
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // See the summary.
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A scheduled backup threw outside its run.")]
    private static partial void ScheduledBackupThrew(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "A backup did not complete: {Message}")]
    private static partial void BackupDidNotComplete(ILogger logger, string message);

    [LoggerMessage(Level = LogLevel.Error, Message = "A backup threw.")]
    private static partial void BackupThrew(ILogger logger, Exception exception);

    // ---- The Storage settings page's port (local ADR 0085 §5) ----


    long IStorageBackup.UploadLimitBytes => BackupUploadLimit.GitHubFileLimitBytes;

    StorageBackupStatus IStorageBackup.Last
    {
        get
        {
            var last = Last;
            return new StorageBackupStatus(
                last.SucceededAt,
                last.Committed,
                last.Error,
                last.DailyCopies,
                last.LastCopyBytes is { } bytes ? BackupUploadLimit.EncodedBytes(bytes) : null,
                last.LastCopyBytes is { } copy && BackupUploadLimit.IsNearLimit(copy));
        }
    }
}
