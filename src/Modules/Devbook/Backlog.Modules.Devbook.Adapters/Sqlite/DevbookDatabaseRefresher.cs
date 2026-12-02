using System.Collections.Concurrent;
using Backlog.Modules.Devbook.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Backlog.Modules.Devbook.Contracts.Database;

namespace Backlog.Modules.Devbook.Adapters.Sqlite;

/// <summary>
/// Keeps each repository's devbook database current, in the background, when
/// the repository is read — the "on open" refresh of local ADR 0015.
///
/// <para><see cref="StartForApp"/> configures <see cref="DevbookDatabaseLocation"/>
/// with the app's devbook cache folder and makes the refresher the observer every
/// database ask reports to. An ask schedules a check for that repository and returns at once;
/// the read that triggered it carries on down ADR 0004's ladder with whatever
/// exists now, so nothing ever waits on a build. A check is one directory walk
/// and one <c>stat</c> per input (<see cref="DevbookDatabaseBuilder.IsCurrent"/>),
/// and a rebuild happens only when the database is absent, in another schema
/// version, or any input changed.</para>
///
/// <para>One check per repository at a time, and none again within
/// <see cref="QuietInterval"/> of the last, so a panel asking a dozen times while
/// it draws costs one walk. Nothing runs at startup: a repository nobody opens is
/// never checked. Disposing cancels a build in flight; the half-built temporary
/// file is removed and the old database, if any, stays.</para>
///
/// <para>A folder outside every repository, such as the Brain, can also be
/// watched (<see cref="Watch"/>): its files change from outside the app — the
/// folder's own sync brings another machine's edits — so a change in the folder
/// is itself an ask. Changes inside the quiet interval collapse into one check at
/// its end rather than being dropped, so the last edit of a burst is always
/// built. A folder registered under a corpus profile
/// (<see cref="DevbookDatabaseLocation.RegisterCorpus"/>) is built under that
/// profile.</para>
///
/// <para>Each check then fills the semantic tier: the chapters the database has no
/// vector for are embedded through the <see cref="IDevbookChapterEmbedder"/> the
/// app supplies (<see cref="DevbookChapterEmbeddings"/>), into the same file in
/// app storage. With no embedder, or one that is not available — no deployment
/// configured, or one that refused — nothing is called and the database answers
/// by words alone.</para>
/// </summary>
public sealed partial class DevbookDatabaseRefresher : IDevbookDatabaseRefresher, IDisposable
{
    /// <summary>The default gap between two checks of one repository.</summary>
    public static readonly TimeSpan DefaultQuietInterval = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>The normalized roots <see cref="Watch"/> is watching.</summary>
    private readonly ConcurrentDictionary<string, byte> _watched = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stopping = new();
    private readonly Func<string?> _devbookCacheDirectory;
    private readonly ILogger _logger;
    private readonly TimeProvider _time;
    private readonly Func<string, IDisposable?> _watch;
    private readonly Func<IDevbookChapterEmbedder?> _embedder;

    /// <summary>The location an app refresher attached; null for one a caller
    /// constructs itself.</summary>
    private IDisposable? _location;

    public DevbookDatabaseRefresher(
        Func<string?> devbookCacheDirectory,
        ILogger<DevbookDatabaseRefresher>? logger = null,
        TimeSpan? quietInterval = null,
        TimeProvider? time = null,
        Func<string, Action, IDisposable?>? watchFolder = null,
        Func<IDevbookChapterEmbedder?>? embedder = null)
    {
        ArgumentNullException.ThrowIfNull(devbookCacheDirectory);

        _devbookCacheDirectory = devbookCacheDirectory;
        _logger = logger ?? NullLogger<DevbookDatabaseRefresher>.Instance;
        _time = time ?? TimeProvider.System;
        QuietInterval = quietInterval ?? DefaultQuietInterval;
        _embedder = embedder ?? (static () => null);

        var watch = watchFolder ?? WatchFolder;
        _watch = root => watch(root, () => NotifyChanged(root));
    }

    /// <summary>
    /// The app's refresher: builds databases under
    /// <paramref name="devbookCacheDirectory"/> and hears every ask
    /// <see cref="DevbookDatabaseLocation"/> answers, which it is pointed at the
    /// same folder for, until it is disposed: then the location is handed back to
    /// whatever configured it before (<see cref="DevbookDatabaseLocation.Attach"/>).
    /// One per host, created by the composition root.
    /// </summary>
    public static DevbookDatabaseRefresher StartForApp(
        Func<string?> devbookCacheDirectory,
        ILogger<DevbookDatabaseRefresher>? logger = null,
        Func<IDevbookChapterEmbedder?>? embedder = null)
    {
        var refresher = new DevbookDatabaseRefresher(devbookCacheDirectory, logger, embedder: embedder);
        refresher._location = DevbookDatabaseLocation.Attach(devbookCacheDirectory, refresher.Request);
        return refresher;
    }

    /// <summary>How long after a check of a repository another ask for it is
    /// ignored.</summary>
    public TimeSpan QuietInterval { get; }

    /// <summary>Raised, off the UI thread, with the repository root whose
    /// database was just rebuilt, so a surface showing "unavailable" can ask
    /// again.</summary>
    public event Action<string>? Rebuilt;

    /// <summary>
    /// Schedules a check of <paramref name="repositoryRoot"/> unless one is
    /// running or ran within <see cref="QuietInterval"/>. Never blocks.
    /// </summary>
    public void Request(string repositoryRoot)
    {
        if (_stopping.IsCancellationRequested) return;
        if (DevbookDatabaseLocation.NormalizedRoot(repositoryRoot) is not { } key) return;

        var now = _time.GetUtcNow();
        var entry = _entries.GetOrAdd(key, _ => new Entry());

        lock (entry)
        {
            if (entry.Running is { IsCompleted: false }) return;
            if (entry.LastChecked is { } last && now - last < QuietInterval) return;

            entry.LastChecked = now;
            var stopping = _stopping.Token;
            entry.Running = Task.Run(() => RefreshCoreAsync(repositoryRoot, stopping));
        }
    }

    /// <summary>
    /// Says that something in the folder at <paramref name="root"/> changed:
    /// schedules a check now, or — when one is running or ran within
    /// <see cref="QuietInterval"/> — one check when the interval ends, however
    /// many changes arrive before it. Never blocks.
    /// </summary>
    public void NotifyChanged(string root)
    {
        if (_stopping.IsCancellationRequested) return;
        if (DevbookDatabaseLocation.NormalizedRoot(root) is not { } key) return;

        var now = _time.GetUtcNow();
        var entry = _entries.GetOrAdd(key, _ => new Entry());

        lock (entry)
        {
            // Checked again under the lock Dispose sweeps under, so no timer is
            // made after the sweep.
            if (entry.Deferred is not null || _stopping.IsCancellationRequested) return;

            var due = entry.Running is { IsCompleted: false }
                ? QuietInterval
                : entry.LastChecked is { } last ? last + QuietInterval - now : TimeSpan.Zero;

            if (due > TimeSpan.Zero)
            {
                entry.Deferred = _time.CreateTimer(_ => Deferred(root, entry), null, due, Timeout.InfiniteTimeSpan);
                return;
            }
        }

        Request(root);
    }

    private void Deferred(string root, Entry entry)
    {
        lock (entry)
        {
            entry.Deferred?.Dispose();
            entry.Deferred = null;
        }

        NotifyChanged(root);
    }

    /// <summary>
    /// Watches the folder at <paramref name="root"/>: registers it under
    /// <paramref name="profile"/> (<see cref="DevbookDatabaseLocation.RegisterCorpus"/>),
    /// checks it now, and checks it again whenever a file or folder in it is
    /// added, removed, renamed, written, or has its attributes changed — which is
    /// how a OneDrive placeholder announces it was hydrated — at most once per
    /// <see cref="QuietInterval"/>. Dispose the result to stop watching; a folder
    /// that does not exist is not watched.
    /// </summary>
    public IDisposable Watch(string root, DevbookCorpusProfile profile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(profile);

        DevbookDatabaseLocation.RegisterCorpus(profile, root);
        var key = DevbookDatabaseLocation.NormalizedRoot(root);
        if (key is not null) _watched.TryAdd(key, 0);

        var watcher = _watch(root);
        NotifyChanged(root);

        return new Watching(watcher, () =>
        {
            if (key is not null) _watched.TryRemove(key, out _);
        });
    }

    /// <summary>A recursive watch over every change a build reads, calling
    /// <paramref name="changed"/> on each — and on an overflowed buffer, after
    /// which anything may have changed.</summary>
    private static IDisposable? WatchFolder(string root, Action changed)
    {
        if (!Directory.Exists(root)) return null;

        try
        {
            var watcher = new FileSystemWatcher(root)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                    | NotifyFilters.Size | NotifyFilters.Attributes
            };
            // A dot-folder — .git, .obsidian, .trash — holds no note, and an editor
            // rewriting its own state there every few seconds would keep a walk
            // of the whole folder running once per quiet interval.
            void Changed(string fullPath)
            {
                var relative = Path.GetRelativePath(root, fullPath);
                if (relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(segment => segment.StartsWith('.') && segment is not "." and not "..")) return;
                changed();
            }

            watcher.Changed += (_, e) => Changed(e.FullPath);
            watcher.Created += (_, e) => Changed(e.FullPath);
            watcher.Deleted += (_, e) => Changed(e.FullPath);
            watcher.Renamed += (_, e) =>
            {
                Changed(e.OldFullPath);
                Changed(e.FullPath);
            };
            watcher.Error += (_, _) => changed();
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Checks <paramref name="repositoryRoot"/> now and rebuilds its database if
    /// it is not current, then embeds what it is missing, waiting for the answer.
    /// Returns whether a build ran.
    /// For a caller that must have the database — a test, a command. The walk and
    /// the build run on the pool, so a caller on the UI thread waits without
    /// blocking it.
    /// </summary>
    public async Task<bool> RefreshAsync(string repositoryRoot, CancellationToken cancellationToken = default)
    {
        // Disposed only once the check has finished: the build asks this token
        // whether to stop for as long as it runs.
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token, cancellationToken);
        var token = linked.Token;

        return await Task.Run(() => RefreshAsyncCore(repositoryRoot, token), token).ConfigureAwait(false);
    }

    /// <summary>The check in flight or last run for a repository, for a caller
    /// that wants to wait on the background work it triggered.</summary>
    public Task Pending(string repositoryRoot) =>
        DevbookDatabaseLocation.NormalizedRoot(repositoryRoot) is { } key
        && _entries.TryGetValue(key, out var entry)
        && entry.Running is { } running
            ? running
            : Task.CompletedTask;

    private async Task RefreshCoreAsync(string repositoryRoot, CancellationToken cancellationToken)
    {
        try
        {
            await RefreshAsyncCore(repositoryRoot, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Stopping. The old database, if any, stays.
        }
        catch (Exception exception)
        {
            // A failed build costs speed, never correctness: the readers stay on
            // the Markdown path and the next check tries again.
            DatabaseBuildFailed(_logger, exception, repositoryRoot);

            // A watched folder has no next ask to wait for — its changes are the
            // asks — so a build that failed, say on a file its sync client was
            // still writing, is tried again after the quiet interval.
            if (DevbookDatabaseLocation.NormalizedRoot(repositoryRoot) is { } key && _watched.ContainsKey(key)) NotifyChanged(repositoryRoot);
        }
    }

    private async Task<bool> RefreshAsyncCore(string repositoryRoot, CancellationToken cancellationToken)
    {
        if (_devbookCacheDirectory() is not { Length: > 0 } cache) return false;
        if (DevbookDatabaseLocation.PathFor(Path.Combine(cache, DevbookDatabaseLocation.DatabasesFolderName), repositoryRoot) is not { } target) return false;
        var profile = DevbookDatabaseLocation.ProfileFor(repositoryRoot);
        if (!Directory.Exists(repositoryRoot) || !DevbookDatabaseBuilder.HasDevbook(repositoryRoot, profile)) return false;

        var built = !DevbookDatabaseBuilder.IsCurrent(repositoryRoot, target, profile) && Build(repositoryRoot, target, profile, cancellationToken);

        // Raised before the vectors: a panel waiting on "unavailable" has its
        // database now, and search by meaning is asked per question anyway.
        if (built) Rebuilt?.Invoke(repositoryRoot);

        await EmbedAsync(repositoryRoot, target, cancellationToken).ConfigureAwait(false);
        return built;
    }

    private bool Build(string repositoryRoot, string target, DevbookCorpusProfile profile, CancellationToken cancellationToken)
    {
        var started = _time.GetTimestamp();
        if (!DevbookDatabaseBuilder.Build(repositoryRoot, target, profile, cancellationToken, _time)) return false;

        DatabaseBuilt(
            _logger,
            repositoryRoot,
            target,
            (long)_time.GetElapsedTime(started).TotalMilliseconds);

        return true;
    }

    /// <summary>
    /// The semantic tier for the database at <paramref name="target"/>: the
    /// chapters it has no vector for, embedded. A failure here costs search by
    /// meaning and nothing else, so it is logged and the database the build just
    /// wrote stays exactly as useful as it was.
    /// </summary>
    private async Task<int> EmbedAsync(string repositoryRoot, string target, CancellationToken cancellationToken)
    {
        if (_embedder() is not { IsAvailable: true } embedder) return 0;

        try
        {
            var started = _time.GetTimestamp();
            var written = await DevbookChapterEmbeddings.EmbedMissingAsync(target, embedder, cancellationToken).ConfigureAwait(false);

            if (written > 0)
            {
                ChaptersEmbedded(
                    _logger,
                    written,
                    repositoryRoot,
                    embedder.Model,
                    (long)_time.GetElapsedTime(started).TotalMilliseconds);
            }

            return written;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Anything at all: the build before this succeeded and stays, and a
            // failure here must not be reported as the build's.
            EmbeddingFailed(_logger, exception, repositoryRoot);
            return 0;
        }
    }

    /// <summary>Cancels any build in flight. The token source is deliberately not
    /// disposed: a background check still holding its token must be able to ask
    /// it whether to stop.</summary>
    public void Dispose()
    {
        // First, so no ask reaches this refresher, or the delegates of the host it
        // belongs to, once it is stopping.
        _location?.Dispose();
        _stopping.Cancel();

        foreach (var entry in _entries.Values)
        {
            lock (entry)
            {
                entry.Deferred?.Dispose();
                entry.Deferred = null;
            }
        }
    }

    private sealed class Entry
    {
        public Task? Running { get; set; }

        public DateTimeOffset? LastChecked { get; set; }

        /// <summary>The one check a change inside the quiet interval scheduled
        /// for its end, or null.</summary>
        public ITimer? Deferred { get; set; }
    }

    private sealed class Watching(IDisposable? watcher, Action stopped) : IDisposable
    {
        public void Dispose()
        {
            watcher?.Dispose();
            stopped();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Building the devbook database for {RepositoryRoot} failed; the Devbook reads Markdown until the next check.")]
    private static partial void DatabaseBuildFailed(ILogger logger, Exception exception, string repositoryRoot);

    [LoggerMessage(Level = LogLevel.Information, Message = "Built the devbook database for {RepositoryRoot} at {DatabasePath} in {ElapsedMilliseconds} ms.")]
    private static partial void DatabaseBuilt(ILogger logger, string repositoryRoot, string databasePath, long elapsedMilliseconds);

    [LoggerMessage(Level = LogLevel.Information, Message = "Embedded {ChapterCount} devbook chapters for {RepositoryRoot} with {EmbeddingModel} in {ElapsedMilliseconds} ms.")]
    private static partial void ChaptersEmbedded(ILogger logger, int chapterCount, string repositoryRoot, string embeddingModel, long elapsedMilliseconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Embedding the devbook chapters for {RepositoryRoot} failed; search by meaning waits for the next check.")]
    private static partial void EmbeddingFailed(ILogger logger, Exception exception, string repositoryRoot);
}
