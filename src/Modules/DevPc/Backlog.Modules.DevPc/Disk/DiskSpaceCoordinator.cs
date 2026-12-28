using Backlog.Modules.DevPc.Contracts;

namespace Backlog.Modules.DevPc.Disk;

/// <summary>
/// Disk space over its ports: reads the watched drives against the limits in Settings on start and
/// every hour, lists the worktrees through the script once a drive is low, keeps a worktree in use off
/// the offer, and passes the script only the worktrees the person confirmed that are still offered.
/// </summary>
/// <remarks>Feature: .devbook/domain/dev-pc-management/features.md#disk-space</remarks>
public sealed class DiskSpaceCoordinator : IDiskSpace, IDisposable
{
    /// <summary>How often the drives are read while the app is open.</summary>
    public static readonly TimeSpan CheckEvery = TimeSpan.FromHours(1);

    /// <summary>Why a path passed for removal was not passed on: the last list did not offer it.</summary>
    public const string NotOfferedReason = "It is not on the list of worktrees that can go.";

    private readonly IDevPcsSettingsStore _settings;
    private readonly IDriveSpaceReader _drives;
    private readonly IWorktreeScript _script;
    private readonly ISessionLogTimes _sessionLogs;
    private readonly TimeProvider _time;
    private readonly IReadOnlyList<string> _watched;
    private readonly IDevPcsToolList? _toolList;
    private readonly Lock _gate = new();

    // The roots some listing read, so what is on them is known; every other root's worktrees are not.
    private readonly HashSet<string> _readRoots = new(StringComparer.OrdinalIgnoreCase);

    // Whether the last listing could not read a root, and whether the tool list was read while it ran.
    private bool _rootUnread;
    private bool _toolListRead;
    private DiskSpaceReading _current = DiskSpaceReading.None;
    private Task<DiskSpaceReading>? _listing;
    private ITimer? _timer;

    /// <param name="settings">Where the limits are read from at every check.</param>
    /// <param name="drives">Reads a drive's space.</param>
    /// <param name="script">The worktree script the list names.</param>
    /// <param name="sessionLogs">When a worktree's session logs were written.</param>
    /// <param name="time">The clock of the hourly check and the in-use rule.</param>
    /// <param name="watched">The drives to check; <see cref="DiskLimits.WatchedDrives"/> when null.</param>
    /// <param name="toolList">The list that names the script: a listing that could not read a drive runs again
    /// once this is read; null when the script needs no list.</param>
    public DiskSpaceCoordinator(
        IDevPcsSettingsStore settings,
        IDriveSpaceReader drives,
        IWorktreeScript script,
        ISessionLogTimes sessionLogs,
        TimeProvider time,
        IReadOnlyList<string>? watched = null,
        IDevPcsToolList? toolList = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _drives = drives ?? throw new ArgumentNullException(nameof(drives));
        _script = script ?? throw new ArgumentNullException(nameof(script));
        _sessionLogs = sessionLogs ?? throw new ArgumentNullException(nameof(sessionLogs));
        _time = time ?? throw new ArgumentNullException(nameof(time));
        _watched = [.. (watched ?? DiskLimits.WatchedDrives).Select(DiskLimits.DriveOf)];
        _toolList = toolList;
        if (_toolList is not null) _toolList.Reloaded += OnToolListRead;
    }

    public DiskSpaceReading Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public event Action? Changed;

    /// <summary>The listing running now, so a test can wait for it; completed when none runs.</summary>
    internal Task Completion
    {
        get
        {
            lock (_gate)
            {
                return _listing ?? Task.CompletedTask;
            }
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_timer is not null)
            {
                return;
            }

            _timer = _time.CreateTimer(_ => _ = CheckQuietlyAsync(), null, CheckEvery, CheckEvery);
        }

        _ = CheckQuietlyAsync();
    }

    public Task<DiskSpaceReading> CheckAsync(CancellationToken ct = default)
    {
        var reading = ReadDrives();

        if (reading.LowDrives.Count > 0)
        {
            BeginListing();
        }

        return Task.FromResult(reading);
    }

    public async Task<DiskSpaceReading> ListAsync(CancellationToken ct = default)
    {
        ReadDrives();

        return await BeginListing().WaitAsync(ct).ConfigureAwait(false);
    }

    public async Task<DiskCleanup> RemoveAsync(IReadOnlyCollection<string> worktrees, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(worktrees);

        // A listing still running would put back what this removes when it ends.
        await Completion.WaitAsync(ct).ConfigureAwait(false);

        var chosen = worktrees.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var listed = (Current.Worktrees ?? []).ToDictionary(worktree => worktree.Path, StringComparer.OrdinalIgnoreCase);
        var outcomes = new Dictionary<string, WorktreeRemoval>(StringComparer.OrdinalIgnoreCase);

        // In use is asked again now: a session may have started in the worktree since the list was made.
        var offered = chosen.Where(path => listed.TryGetValue(path, out var worktree) && worktree.Verdict is WorktreeVerdict.Removable).ToList();
        var logs = _sessionLogs.WritesFor(offered);
        var now = _time.GetUtcNow();
        var passed = new List<string>();

        foreach (var path in chosen)
        {
            if (!offered.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                outcomes[path] = new WorktreeRemoval(path, WorktreeRemovalAction.Kept, NotOfferedReason, SizeOf(listed, path));
            }
            else if (WorktreeInUse.IsInUse(listed[path].LastWrite, logs.GetValueOrDefault(path) ?? [], now))
            {
                outcomes[path] = new WorktreeRemoval(path, WorktreeRemovalAction.Kept, WorktreeCandidate.InUseReason, SizeOf(listed, path));
            }
            else
            {
                passed.Add(path);
            }
        }

        var before = ReadSpaces();
        var inUseSince = now - WorktreeInUse.Window;

        // The script finds a worktree through its repository, which may sit on another drive: each goes
        // to the root it was listed under.
        foreach (var group in passed.GroupBy(path => listed[path].Root ?? $"{DiskLimits.DriveOf(path)}\\", StringComparer.OrdinalIgnoreCase))
        {
            foreach (var removal in await RemoveUnderAsync(group.Key, [.. group], inUseSince, ct).ConfigureAwait(false))
            {
                outcomes[removal.Path] = removal with { SizeBytes = SizeOf(listed, removal.Path) };
            }
        }

        var after = ReadSpaces();
        var removed = outcomes.Values.Where(removal => removal.Action is WorktreeRemovalAction.Removed).Select(removal => removal.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        lock (_gate)
        {
            var left = _current.Worktrees?.Where(worktree => !removed.Contains(worktree.Path)).ToList();
            _current = _current with { Worktrees = left };
        }

        ReadDrives();

        return new DiskCleanup([.. chosen.Select(path => outcomes[path])], before, after);
    }

    public void Dispose()
    {
        if (_toolList is not null) _toolList.Reloaded -= OnToolListRead;

        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    /// <summary>The hourly check, which has nobody to throw to: a failure leaves the last reading.</summary>
    private async Task CheckQuietlyAsync()
    {
        try
        {
            await CheckAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The next hour checks again.
        }
    }

    /// <summary>Reads the watched drives against the limits now, keeping the worktrees last listed.</summary>
    private DiskSpaceReading ReadDrives()
    {
        var limits = _settings.Load().DiskLimits;
        var spaces = ReadSpaces();
        DiskSpaceReading reading;

        lock (_gate)
        {
            reading = _current with
            {
                Drives = [.. spaces.Select(space => new DriveReading(space, limits.For(space.Name), DiskLimit.IsLow(space, limits.For(space.Name))))],
                CheckedAt = _time.GetUtcNow()
            };
            reading = WithFreeable(reading);
            _current = reading;
        }

        Changed?.Invoke();

        return reading;
    }

    /// <summary>The watched drives that exist, in their order; a missing one is left out.</summary>
    private List<DriveSpace> ReadSpaces() =>
        [.. _watched.Select(_drives.Read).OfType<DriveSpace>()];

    /// <summary>The listing running now, or a new one when none is.</summary>
    private Task<DiskSpaceReading> BeginListing()
    {
        lock (_gate)
        {
            // The task may still be raising its last change when its listing is over.
            if (_current.IsListing && _listing is { } running)
            {
                return running;
            }

            _toolListRead = false;
            _current = _current with { IsListing = true };
            _listing = Task.Run(ListWorktreesAsync);
        }

        Changed?.Invoke();

        lock (_gate)
        {
            return _listing;
        }
    }

    /// <summary>Lists the worktrees again when the last listing could not read a drive. A listing still running
    /// does it itself when it ends: its script may have asked for the list before it was there. A read that found
    /// no list changes nothing, and a listing makes such reads itself, so listing again for one would never end.</summary>
    private void OnToolListRead()
    {
        if (_toolList?.Current is not { Found: true })
        {
            return;
        }

        lock (_gate)
        {
            if (_current.IsListing)
            {
                _toolListRead = true;
                return;
            }

            if (!_rootUnread)
            {
                return;
            }
        }

        BeginListing();
    }

    /// <summary>Lists the worktrees, and once more when a drive could not be read and the tool list was read
    /// meanwhile.</summary>
    private async Task<DiskSpaceReading> ListWorktreesAsync()
    {
        var reading = await ListWorktreesOnceAsync().ConfigureAwait(false);

        bool again;
        lock (_gate)
        {
            again = _rootUnread && _toolListRead;
        }

        return again ? await BeginListing().ConfigureAwait(false) : reading;
    }

    /// <summary>Lists the worktrees; whatever fails, the listing ends with its problem recorded, so
    /// <see cref="DiskSpaceReading.IsListing"/> never stays set and a removal never waits on a faulted listing.</summary>
    private async Task<DiskSpaceReading> ListWorktreesOnceAsync()
    {
        try
        {
            return await ListWorktreesUnguardedAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            DiskSpaceReading reading;
            lock (_gate)
            {
                reading = _current with
                {
                    ListProblem = $"The worktrees could not be listed: {exception.Message}",
                    IsListing = false
                };
                _current = reading;
            }

            Changed?.Invoke();

            return reading;
        }
    }

    private async Task<DiskSpaceReading> ListWorktreesUnguardedAsync()
    {
        var found = new List<WorktreeCandidate>();
        var problems = new List<string>();
        var read = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unread = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var drive in Current.Drives)
        {
            var root = $"{drive.Name}\\";
            try
            {
                var report = await _script.ReportAsync(root).ConfigureAwait(false);
                found.AddRange(report.Worktrees.Select(worktree => worktree with { Root = root }));
                if (report.Problem is { } problem)
                {
                    problems.Add(problem);
                    unread.Add(root);
                }
                else
                {
                    read.Add(root);
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                problems.Add($"The worktrees on {drive.Name} could not be listed: {exception.Message}");
                unread.Add(root);
            }
        }

        lock (_gate)
        {
            _rootUnread = unread.Count > 0;
        }

        // A report that failed says nothing about its root, so what was listed there before still stands.
        found.AddRange((Current.Worktrees ?? []).Where(worktree => worktree.Root is { } root && unread.Contains(root)));

        var unique = found.DistinctBy(worktree => worktree.Path, StringComparer.OrdinalIgnoreCase).ToList();
        var logs = _sessionLogs.WritesFor([.. unique.Select(worktree => worktree.Path)]);
        var now = _time.GetUtcNow();

        var worktrees = unique
            .Select(worktree => worktree.Verdict is WorktreeVerdict.Removable
                && WorktreeInUse.IsInUse(worktree.LastWrite, logs.GetValueOrDefault(worktree.Path) ?? [], now)
                    ? worktree with { Verdict = WorktreeVerdict.Keep, Reason = WorktreeCandidate.InUseReason }
                    : worktree)
            .OrderBy(worktree => worktree.Verdict)
            .ThenByDescending(worktree => worktree.SizeBytes)
            .ToList();

        DiskSpaceReading reading;
        lock (_gate)
        {
            // Nothing was read, now or before: the worktrees are unknown, not none.
            var unknown = _current.Worktrees is null && read.Count == 0 && unread.Count > 0;
            _readRoots.UnionWith(read);

            reading = WithFreeable(_current with
            {
                Worktrees = unknown ? null : worktrees,
                ListedAt = unknown ? _current.ListedAt : now,
                ListProblem = problems.Count > 0 ? string.Join(" ", problems.Distinct(StringComparer.Ordinal)) : null,
                IsListing = false
            });
            _current = reading;
        }

        Changed?.Invoke();

        return reading;
    }

    private async Task<IReadOnlyList<WorktreeRemoval>> RemoveUnderAsync(
        string root,
        IReadOnlyList<string> paths,
        DateTimeOffset inUseSince,
        CancellationToken ct)
    {
        IReadOnlyList<WorktreeRemoval> answered;
        try
        {
            answered = await _script.RemoveAsync(root, paths, inUseSince, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
        {
            return [.. paths.Select(path => new WorktreeRemoval(path, WorktreeRemovalAction.Failed, exception.Message))];
        }

        // Only an answer about a path that was passed counts; a path without one is reported failed.
        return
        [
            .. paths.Select(path => answered.FirstOrDefault(removal => string.Equals(removal.Path, path, StringComparison.OrdinalIgnoreCase))
                ?? new WorktreeRemoval(path, WorktreeRemovalAction.Failed, "The worktree script did not say what became of it."))
        ];
    }

    /// <summary>The reading with what the worktrees that can go hold on each drive: null on a drive no listing
    /// read, unless one is known there through another drive. The caller holds the lock.</summary>
    private DiskSpaceReading WithFreeable(DiskSpaceReading reading) =>
        reading.Worktrees is not { } worktrees
            ? reading
            : reading with
            {
                Drives =
                [
                    .. reading.Drives.Select(drive => drive with { FreeableBytes = FreeableOn(drive.Name, worktrees) })
                ]
            };

    private long? FreeableOn(string drive, IReadOnlyList<WorktreeCandidate> worktrees)
    {
        var there = worktrees
            .Where(worktree => worktree.Verdict is WorktreeVerdict.Removable && string.Equals(worktree.Drive, drive, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return there.Count > 0 || _readRoots.Contains($"{drive}\\") ? there.Sum(worktree => worktree.SizeBytes) : null;
    }

    private static long SizeOf(Dictionary<string, WorktreeCandidate> listed, string path) =>
        listed.TryGetValue(path, out var worktree) ? worktree.SizeBytes : 0;
}
