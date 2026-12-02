using System.Collections.Concurrent;
using System.Text.Json;
using Backlog.Infrastructure.GitHub;
using Backlog.Infrastructure.FileSystem;

namespace Backlog.Modules.Devbook.Adapters.FileSystem;

/// <summary>
/// The disk half of <see cref="IDevbookSnapshotCache"/>: where the copy of a
/// branch goes, how its index and its files are kept in step with the commit
/// they came from, and how a caller asks whether either is here.
/// <para>
/// It lives here rather than beside the port because the network half stays in
/// <c>Backlog.Infrastructure.GitHub</c>, behind <see cref="IGitHubTreeClient"/>
/// and <see cref="IGitHubBranchCatalog"/>, and that adapter may not reach for
/// this one — the architecture tests enforce the direction. The cache root
/// arrives as a delegate for the same reason.
/// </para>
/// <para>
/// One branch on disk is four things under its folder: <c>snapshot.json</c>
/// (which commit), <c>index.json</c> (every path in it), <c>fetched.json</c>
/// (which files are here, at which blob id), and <c>tree/</c> (the files).
/// The invariant every write keeps is that a file under <c>tree/</c> is the
/// indexed commit's version of that path: a refresh that moves the commit
/// deletes what changed before it says the new commit is here, so a reader
/// never finds yesterday's chapter under today's index.
/// </para>
/// </summary>
/// <param name="time">The clock a refresh is stamped from (app-defaults ADR 0005); the
/// system's when not given.</param>
public sealed class DevbookSnapshotCache(
    Func<string> cacheRoot,
    IGitHubTreeClient trees,
    IGitHubBranchCatalog branches,
    TimeProvider? time = null) : IDevbookSnapshotCache
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>The folder name standing in for "whatever this repository calls
    /// its default branch". The cache is keyed on what was configured rather
    /// than on what that resolved to, because resolving needs the network and
    /// <see cref="SnapshotPath"/> may not.</summary>
    private const string DefaultBranchKey = "_default";

    /// <summary>How many blobs are in flight at once when an area is filled in.
    /// Enough that a folder of a hundred chapters is seconds rather than a
    /// minute; few enough not to trip GitHub's secondary rate limit, which
    /// counts concurrent requests rather than requests per hour.</summary>
    private const int DownloadConcurrency = 4;

    private readonly Func<string> _cacheRoot = cacheRoot ?? throw new ArgumentNullException(nameof(cacheRoot));
    private readonly IGitHubTreeClient _trees = trees ?? throw new ArgumentNullException(nameof(trees));
    private readonly IGitHubBranchCatalog _branches = branches ?? throw new ArgumentNullException(nameof(branches));
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>One writer per branch folder. Two panels asking for two areas of
    /// the same branch at once would otherwise both rewrite <c>fetched.json</c>
    /// from the copy each read, and one of them would lose the other's files.</summary>
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _writers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// <c>index.json</c> and <c>fetched.json</c> as last parsed, by full path,
    /// with the write time and length they were parsed at.
    /// <para>
    /// One page open asks about a branch a dozen times, and the index can hold a
    /// hundred thousand paths: parsing it per question was most of what opening a
    /// branch's chapter cost. A copy is used only while the file on disk still
    /// has the stamp it was parsed at, so a write from another process is read
    /// again; this instance's own writes drop the copy outright, so its next read
    /// never meets the previous commit in memory.
    /// </para>
    /// <para>
    /// <c>snapshot.json</c> is not held: it is a few bytes, and it is the file a
    /// refresh writes last to say the new commit is here.
    /// </para>
    /// </summary>
    private readonly ConcurrentDictionary<string, Parsed> _parsed = new(StringComparer.OrdinalIgnoreCase);

    private int _indexParses;
    private int _fetchedParses;

    /// <summary>How many times an <c>index.json</c> has been parsed whole — what
    /// the tests hold to "once per change".</summary>
    internal int IndexParses => Volatile.Read(ref _indexParses);

    /// <summary>How many times a <c>fetched.json</c> has been parsed.</summary>
    internal int FetchedParses => Volatile.Read(ref _fetchedParses);

    public string SnapshotPath(GitHubRepositoryRef repository, string? branch)
    {
        ArgumentNullException.ThrowIfNull(repository);

        return Path.Combine(BranchRoot(repository, branch), "tree");
    }

    /// <summary>
    /// The state file and the index have to name the same commit. An index is
    /// written before the state that points at it, so between the two a reader
    /// finds an old state beside a new index — and answering "fetched" then
    /// would hand out a menu of one commit under the name of another. The
    /// mismatch reads as "not fetched", which the next call settles.
    /// <para>
    /// The index's commit is read without its entries: from the copy already
    /// parsed when there is one, otherwise from the head of the file, where every
    /// index this class writes names it. Only an index that does not — an older
    /// or hand-written one — is parsed whole to find out.
    /// </para>
    /// </summary>
    public DevbookSnapshot? TryRead(GitHubRepositoryRef repository, string? branch) =>
        ReadState(repository, branch) is { } state
        && IndexSha(IndexPath(repository, branch)) is { Length: > 0 } indexed
        && string.Equals(indexed, state.Sha, StringComparison.OrdinalIgnoreCase)
            ? new DevbookSnapshot(state.Branch!, state.Sha!, state.FetchedUtc)
            : null;

    public DevbookSnapshotIndex? TryReadIndex(GitHubRepositoryRef repository, string? branch)
    {
        ArgumentNullException.ThrowIfNull(repository);

        if (TryRead(repository, branch) is not { } snapshot) return null;

        var index = ReadIndex(IndexPath(repository, branch));
        if (index?.Entries is null || !string.Equals(index.Sha, snapshot.Sha, StringComparison.OrdinalIgnoreCase)) return null;

        var fetched = ReadFetched(FetchedPath(repository, branch));

        return new DevbookSnapshotIndex(
            snapshot,
            index.Entries,
            fetched?.Paths ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            index.Truncated);
    }

    public async Task<DevbookSnapshotResult> CheckAsync(
        GitHubRepositoryRef repository,
        string? branch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);

        var (result, _) = await CheckHeadAsync(repository, branch, cancellationToken).ConfigureAwait(false);
        return result;
    }

    public async Task<DevbookSnapshotResult> FetchAsync(
        GitHubRepositoryRef repository,
        string? branch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);

        var (check, head) = await CheckHeadAsync(repository, branch, cancellationToken).ConfigureAwait(false);
        if (!check.Behind || head is null) return check;

        GitHubTreeListing listing;
        try
        {
            listing = await _trees.ListTreeAsync(repository, head.Sha, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is GitHubException or GitHubNotConfiguredException)
        {
            // The index that was already there is untouched, so the caller keeps
            // reading the copy it had rather than losing it to a failed refresh.
            return DevbookSnapshotResult.Failed(check.Snapshot, exception.Message);
        }

        var writer = Writer(repository, branch);
        await writer.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Two panels opening one branch at once both find no index, both
            // list the commit, and both arrive here. The second to take the lock
            // finds the first's index already at the head and leaves it alone —
            // replacing it again would only re-run the pruning walk and, for
            // the moment it took, hide an index that was perfectly good.
            if (TryRead(repository, branch) is { } landed && string.Equals(landed.Sha, head.Sha, StringComparison.OrdinalIgnoreCase))
            {
                return new DevbookSnapshotResult(landed, false, false, $"Up to date with {head.Branch}.");
            }

            ReplaceIndex(repository, branch, head, listing);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return DevbookSnapshotResult.Failed(check.Snapshot, exception.Message);
        }
        finally
        {
            writer.Release();
        }

        var snapshot = new DevbookSnapshot(head.Branch, head.Sha, _time.GetUtcNow());

        return new DevbookSnapshotResult(snapshot, true, false, $"Updated to the latest {head.Branch}.");
    }

    public async Task<DevbookSnapshotResult> EnsureAsync(
        GitHubRepositoryRef repository,
        string? branch,
        IReadOnlyCollection<string> selection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(selection);

        var index = TryReadIndex(repository, branch);
        if (index is null)
        {
            var fetched = await FetchAsync(repository, branch, cancellationToken).ConfigureAwait(false);
            index = TryReadIndex(repository, branch);
            if (index is null) return fetched.Snapshot is null ? fetched : DevbookSnapshotResult.Failed(null, fetched.Message ?? "The branch index could not be read.");
        }

        var wanted = DevbookSnapshotSelection.Select(index.Entries, selection);
        var onDisk = ReadFetched(FetchedPath(repository, branch))?.Map ?? EmptyMap;
        var tree = SnapshotPath(repository, branch);

        var missing = wanted
            .Where(entry => !(onDisk.TryGetValue(entry.Path, out var sha)
                              && string.Equals(sha, entry.Sha, StringComparison.OrdinalIgnoreCase)
                              && File.Exists(FullPath(tree, entry.Path))))
            .ToList();

        if (missing.Count == 0) return new DevbookSnapshotResult(index.Snapshot, false, false, null);

        var writer = Writer(repository, branch);
        await writer.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await DownloadAsync(repository, branch, index.Snapshot, tree, missing, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            writer.Release();
        }
    }

    /// <summary>The check, plus the head it resolved, so a fetch that needs both
    /// makes one call for the branch rather than two.</summary>
    private async Task<(DevbookSnapshotResult Result, GitHubBranchHead? Head)> CheckHeadAsync(
        GitHubRepositoryRef repository,
        string? branch,
        CancellationToken cancellationToken)
    {
        var current = TryRead(repository, branch);

        GitHubBranchHead? head;
        try
        {
            head = await _branches.ResolveHeadAsync(repository, branch, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is GitHubException or GitHubNotConfiguredException)
        {
            return (DevbookSnapshotResult.Failed(current, exception.Message), null);
        }

        if (head is null)
        {
            return (DevbookSnapshotResult.Failed(
                current,
                $"{repository.FullName} has no branch called {BranchLabel(branch)}."), null);
        }

        if (current is not null && string.Equals(current.Sha, head.Sha, StringComparison.OrdinalIgnoreCase))
        {
            return (new DevbookSnapshotResult(current, false, false, $"Up to date with {head.Branch}."), head);
        }

        return (new DevbookSnapshotResult(
            current,
            false,
            true,
            current is null
                ? $"{head.Branch} has not been fetched yet."
                : $"{head.Branch} has moved on since this copy was taken."), head);
    }

    /// <summary>
    /// Puts a new commit's listing in place of the old one.
    /// <para>
    /// Order matters. Every fetched file the new commit changed or dropped is
    /// deleted first, so the tree holds only files the new index still vouches
    /// for; then the index is written, naming its commit; then the state, which
    /// is what makes the branch read as fetched at that commit. Nothing is
    /// deleted up front: the old state and the old index stay a consistent pair
    /// until the new index lands, and from then until the new state lands the
    /// pair disagrees and <see cref="TryRead"/> answers "not fetched" — a window
    /// of one small file write, and never a window in which a reader is handed
    /// a commit it was not asked for. A failure part-way leaves the old state
    /// beside a new index, which reads the same way, and the next call treats
    /// as "fetch the index" — the files that survived are the ones the next
    /// index will list at the same blob id, so they are not fetched twice.
    /// </para>
    /// <para>
    /// Every file under the tree that the record does not vouch for goes too,
    /// not only the ones it does. A tree left by the archive-based snapshot this
    /// replaced holds the whole repository at whatever commit it was taken, with
    /// no record at all; a tree whose record was lost holds files nobody can
    /// date. Either way a reader would find them under the new index and take
    /// them for the new commit's, which is exactly the drift the record exists
    /// to prevent — so the walk is the invariant, and the record is the shortcut
    /// through it.
    /// </para>
    /// </summary>
    private void ReplaceIndex(GitHubRepositoryRef repository, string? branch, GitHubBranchHead head, GitHubTreeListing listing)
    {
        var tree = SnapshotPath(repository, branch);

        Directory.CreateDirectory(tree);

        var incoming = listing.Entries
            .Where(entry => !entry.IsDirectory)
            .ToDictionary(entry => entry.Path, entry => entry.Sha, StringComparer.OrdinalIgnoreCase);

        var fetched = ReadFetched(FetchedPath(repository, branch))?.Map ?? EmptyMap;
        var kept = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (path, sha) in fetched)
        {
            if (incoming.TryGetValue(path, out var current) && string.Equals(current, sha, StringComparison.OrdinalIgnoreCase)
                && File.Exists(FullPath(tree, path)))
            {
                kept[path] = sha;
                continue;
            }

            DeleteFile(FullPath(tree, path));
        }

        DeleteUnrecorded(tree, kept);
        WriteJson(FetchedPath(repository, branch), kept);
        WriteJson(IndexPath(repository, branch), new IndexFile
        {
            Sha = head.Sha,
            Truncated = listing.Truncated,
            Entries = [.. listing.Entries.Select(entry => new IndexEntry { Path = entry.Path, Sha = entry.Sha, Dir = entry.IsDirectory })]
        });
        WriteJson(StatePath(repository, branch), new SnapshotState
        {
            Branch = head.Branch,
            Sha = head.Sha,
            FetchedUtc = _time.GetUtcNow()
        });
    }

    private async Task<DevbookSnapshotResult> DownloadAsync(
        GitHubRepositoryRef repository,
        string? branch,
        DevbookSnapshot snapshot,
        string tree,
        IReadOnlyList<DevbookSnapshotEntry> missing,
        CancellationToken cancellationToken)
    {
        var landed = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? failure = null;

        using var gate = new SemaphoreSlim(DownloadConcurrency);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var downloads = missing.Select(async entry =>
        {
            await gate.WaitAsync(stop.Token).ConfigureAwait(false);
            try
            {
                var bytes = await _trees.ReadBlobAsync(repository, entry.Sha, stop.Token).ConfigureAwait(false);
                WriteFile(tree, entry.Path, bytes);
                landed[entry.Path] = entry.Sha;
            }
            catch (Exception exception) when (exception is GitHubException or GitHubNotConfiguredException
                                                  or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // The first reason is the one reported; the rest are stopped
                // rather than tried, because a credential GitHub refused once it
                // refuses a hundred times, and every one of those is a rate-limit
                // hit against the account.
                Interlocked.CompareExchange(ref failure, exception.Message, null);
                await stop.CancelAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Stopped by a sibling's failure; that sibling reported.
            }
            finally
            {
                gate.Release();
            }
        });

        try
        {
            await Task.WhenAll(downloads).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }

        if (!landed.IsEmpty)
        {
            // A copy: the map read is the one held in memory for every reader.
            var fetched = new Dictionary<string, string>(ReadFetched(FetchedPath(repository, branch))?.Map ?? EmptyMap);
            foreach (var (path, sha) in landed) fetched[path] = sha;

            try
            {
                WriteJson(FetchedPath(repository, branch), fetched);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Files that landed without being recorded are fetched again
                // next time. Wasteful, not wrong, and far better than failing a
                // download that succeeded.
                failure ??= exception.Message;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        return failure is null
            ? new DevbookSnapshotResult(snapshot, true, false, null)
            : new DevbookSnapshotResult(snapshot, !landed.IsEmpty, false, failure);
    }

    /// <summary>Removes every file under the tree that <paramref name="kept"/>
    /// does not name, and every directory that is empty afterwards.</summary>
    private static void DeleteUnrecorded(string tree, Dictionary<string, string> kept)
    {
        if (!Directory.Exists(tree)) return;

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(tree));

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
            if (kept.ContainsKey(relative)) continue;

            DeleteFile(file);
        }

        // Deepest first, so a directory whose only content was directories that
        // just emptied is itself found empty.
        IEnumerable<string> directories;
        try
        {
            directories = Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
                .OrderByDescending(directory => directory.Length)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        foreach (var directory in directories)
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // An empty folder left behind costs nothing and vouches for nothing.
            }
        }
    }

    /// <summary>
    /// Writes one blob where the index says it goes, refusing a path that would
    /// land outside the tree. An index naming <c>../</c> is GitHub's listing
    /// trying to write somewhere it was not invited — refused rather than
    /// sanitized, because a listing doing this is not one to take the rest of.
    /// </summary>
    private static void WriteFile(string tree, string relativePath, byte[] bytes)
    {
        var target = FullPath(tree, relativePath);
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(tree));

        if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"The branch index names a path that escapes the snapshot folder: {relativePath}");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        // Written beside and moved in, so a reader that opens the path mid-write
        // sees either the previous version or the whole new one, never a torn
        // file. A previous version exists only when the same blob is being
        // re-fetched after its record was lost.
        var staging = target + ".fetching";
        File.WriteAllBytes(staging, bytes);
        File.Move(staging, target, overwrite: true);
    }

    private static string FullPath(string tree, string relativePath) =>
        Path.GetFullPath(Path.Combine(tree, relativePath.Replace('/', Path.DirectorySeparatorChar)));

    private SemaphoreSlim Writer(GitHubRepositoryRef repository, string? branch) =>
        _writers.GetOrAdd(BranchRoot(repository, branch), _ => new SemaphoreSlim(1, 1));

    private string BranchRoot(GitHubRepositoryRef repository, string? branch) =>
        Path.Combine(_cacheRoot(), CachePaths.Safe($"{repository.Owner}-{repository.Name}"), BranchKey(branch));

    private string StatePath(GitHubRepositoryRef repository, string? branch) =>
        Path.Combine(BranchRoot(repository, branch), "snapshot.json");

    private string IndexPath(GitHubRepositoryRef repository, string? branch) =>
        Path.Combine(BranchRoot(repository, branch), "index.json");

    private string FetchedPath(GitHubRepositoryRef repository, string? branch) =>
        Path.Combine(BranchRoot(repository, branch), "fetched.json");

    private SnapshotState? ReadState(GitHubRepositoryRef repository, string? branch)
    {
        ArgumentNullException.ThrowIfNull(repository);

        var state = ReadJson<SnapshotState>(StatePath(repository, branch));
        return state?.Sha is null or "" || state.Branch is null or "" ? null : state;
    }

    private static T? ReadJson<T>(string path) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions) : null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void WriteJson<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var staging = path + ".writing";
        File.WriteAllText(staging, JsonSerializer.Serialize(value, JsonOptions));

        // Dropped on both sides of the move: before it, so a read racing the
        // write cannot keep the old copy under a stamp it has not seen yet; after
        // it, so one that parsed in between is not kept either.
        _parsed.TryRemove(path, out _);
        File.Move(staging, path, overwrite: true);
        _parsed.TryRemove(path, out _);
    }

    private static readonly IReadOnlyDictionary<string, string> EmptyMap = new Dictionary<string, string>();

    /// <summary>The commit an index names, as cheaply as it can be had: the
    /// parsed copy while it is current, else the leading <c>sha</c> property,
    /// else the whole parse.</summary>
    private string? IndexSha(string path)
    {
        if (Stamp(path) is not { } stamp) return null;

        if (_parsed.TryGetValue(path, out var hit) && hit.Stamp == stamp && hit.Value is ParsedIndex parsed) return parsed.Sha;

        return ReadLeadingSha(path) ?? ReadIndex(path)?.Sha;
    }

    private ParsedIndex? ReadIndex(string path) =>
        ReadParsed(path, file =>
        {
            Interlocked.Increment(ref _indexParses);

            return ReadJson<IndexFile>(file) is { } index
                ? new ParsedIndex(
                    index.Sha,
                    index.Truncated,
                    index.Entries is null
                        ? null
                        :
                        [
                            .. index.Entries
                                .Where(entry => !string.IsNullOrWhiteSpace(entry.Path) && !string.IsNullOrWhiteSpace(entry.Sha))
                                .Select(entry => new DevbookSnapshotEntry(entry.Path!, entry.Sha!, entry.Dir))
                        ])
                : null;
        });

    private ParsedFetched? ReadFetched(string path) =>
        ReadParsed(path, file =>
        {
            Interlocked.Increment(ref _fetchedParses);

            return ReadJson<Dictionary<string, string>>(file) is { } map
                ? new ParsedFetched(
                    map,
                    new System.Collections.ObjectModel.ReadOnlySet<string>(new HashSet<string>(map.Keys, StringComparer.OrdinalIgnoreCase)))
                : null;
        });

    /// <summary>The parsed copy of <paramref name="path"/> while the file still
    /// has the stamp it was parsed at, otherwise a fresh parse kept under the
    /// stamp read before it. A file replaced between the two reads leaves a copy
    /// under the older stamp, which the next call finds stale and parses again.</summary>
    private T? ReadParsed<T>(string path, Func<string, T?> parse) where T : class
    {
        if (Stamp(path) is not { } stamp)
        {
            _parsed.TryRemove(path, out _);
            return null;
        }

        if (_parsed.TryGetValue(path, out var hit) && hit.Stamp == stamp && hit.Value is T held) return held;

        var value = parse(path);

        if (value is null) _parsed.TryRemove(path, out _);
        else _parsed[path] = new Parsed(stamp, value);

        return value;
    }

    private static FileStamp? Stamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileStamp(info.LastWriteTimeUtc, info.Length) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The <c>sha</c> property at the head of an index, read from its first
    /// kilobytes without touching the entries — or null when it is not there
    /// before them, which sends the caller to the whole parse.
    /// </summary>
    private static string? ReadLeadingSha(string path)
    {
        var buffer = new byte[4096];

        try
        {
            int read;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1))
            {
                read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            }

            var span = buffer.AsSpan(0, read);
            if (span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])) span = span[3..];

            var reader = new Utf8JsonReader(span, isFinalBlock: read < buffer.Length, state: default);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return null;

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var isSha = string.Equals(reader.GetString(), "sha", StringComparison.OrdinalIgnoreCase);

                // The value; a block that ends inside it answers "not here".
                if (!reader.Read()) return null;
                if (isSha) return reader.TokenType == JsonTokenType.String ? reader.GetString() : null;

                // The entries before the commit: not an index this class wrote.
                if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray) return null;
            }

            return null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void DeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left behind rather than fatal: it is no longer recorded as fetched,
            // so nothing vouches for it, and the next fetch of that path
            // overwrites it.
        }
    }

    private static string BranchKey(string? branch) =>
        string.IsNullOrWhiteSpace(branch) ? DefaultBranchKey : CachePaths.Safe(branch.Trim());

    private static string BranchLabel(string? branch) =>
        string.IsNullOrWhiteSpace(branch) ? "its default branch" : branch.Trim();

    private sealed record SnapshotState
    {
        public string? Branch { get; init; }

        public string? Sha { get; init; }

        public DateTimeOffset FetchedUtc { get; init; }
    }

    private readonly record struct FileStamp(DateTime WrittenUtc, long Length);

    private sealed record Parsed(FileStamp Stamp, object Value);

    /// <summary>An index as held in memory: its entries already projected, so a
    /// reader is handed the same list rather than a new copy per call.</summary>
    private sealed record ParsedIndex(string? Sha, bool Truncated, IReadOnlyList<DevbookSnapshotEntry>? Entries);

    /// <summary>The record of what is fetched, as written and as the set of paths
    /// a reader asks about.</summary>
    private sealed record ParsedFetched(IReadOnlyDictionary<string, string> Map, IReadOnlySet<string> Paths);

    private sealed record IndexFile
    {
        public string? Sha { get; init; }

        public bool Truncated { get; init; }

        public List<IndexEntry>? Entries { get; init; }
    }

    private sealed record IndexEntry
    {
        public string? Path { get; init; }

        public string? Sha { get; init; }

        public bool Dir { get; init; }
    }
}
