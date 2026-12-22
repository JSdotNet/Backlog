using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// Each repository's trace table, the <c>trace.json</c> on the evidence ref
/// (<see cref="DevbookEvidence"/>), kept so every heading asks one table. <see cref="Peek"/>
/// answers from what is kept and starts a read when nothing is, raising
/// <see cref="Changed"/> on arrival; no table keeps null. The latest run's table wins.
/// </summary>
public sealed class DevbookTraceStore
{
    /// <summary>How long a kept answer stands before a peek reads the evidence again.
    /// The source itself re-reads its head at most once per recheck interval, so this
    /// only bounds how stale a long-open pane can get.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly IDevbookFolderSource _source;
    private readonly TimeProvider _time;

    private static readonly string[] DefaultBranches = ["main", "master"];

    private readonly Lock _gate = new();
    private long _generation;
    private readonly Dictionary<string, Entry> _tables = new(StringComparer.OrdinalIgnoreCase);

    public DevbookTraceStore(IDevbookFolderSource source, TimeProvider? time = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _time = time ?? TimeProvider.System;
        _source.Changed += Invalidate;
    }

    /// <summary>Raised when a table was read or dropped, so whoever drew marks asks again.</summary>
    public event Action? Changed;

    /// <summary>Forgets every table; the next peek reads the evidence again.</summary>
    public void Invalidate()
    {
        lock (_gate)
        {
            _generation++;
            if (_tables.Count == 0) return;
            _tables.Clear();
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// The table kept for a repository, or null while none is: never read, being read,
    /// or the evidence holds none. A missing or expired answer starts a read in the
    /// background.
    /// </summary>
    public DevbookTraceTable? Peek(string? repositoryAlias)
    {
        var key = repositoryAlias ?? string.Empty;
        DevbookTraceTable? kept;
        long generation;
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            if (_tables.TryGetValue(key, out var entry) && (entry.Reading || now - entry.ReadAt < Lifetime))
            {
                return entry.Table;
            }

            kept = entry?.Table;
            generation = _generation;
            _tables[key] = new Entry(kept, entry?.ReadAt ?? now, Reading: true);
        }

        _ = Task.Run(() => RefreshAsync(key, repositoryAlias, kept, generation));
        return kept;
    }

    /// <summary>Reads a repository's table now, keeps it, and answers it.</summary>
    public async Task<DevbookTraceTable?> LoadAsync(string? repositoryAlias, CancellationToken cancellationToken = default)
    {
        var table = await ReadAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);
        lock (_gate) _tables[repositoryAlias ?? string.Empty] = new Entry(table, _time.GetUtcNow(), Reading: false);
        return table;
    }

    /// <summary>
    /// The table kept for a repository while it is younger than <see cref="Lifetime"/>,
    /// including a kept none; otherwise reads it as <see cref="LoadAsync"/> does. While a
    /// peek's read is in flight the table it keeps answers, and with none kept this reads too.
    /// </summary>
    public Task<DevbookTraceTable?> GetAsync(string? repositoryAlias, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_tables.TryGetValue(repositoryAlias ?? string.Empty, out var entry)
                && (!entry.Reading || entry.Table is not null)
                && _time.GetUtcNow() - entry.ReadAt < Lifetime)
            {
                return Task.FromResult(entry.Table);
            }
        }

        return LoadAsync(repositoryAlias, cancellationToken);
    }

    private async Task RefreshAsync(string key, string? repositoryAlias, DevbookTraceTable? previous, long generation)
    {
        DevbookTraceTable? table;
        try
        {
            table = await ReadAsync(repositoryAlias, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A read that failed keeps what was there and is tried again after a lifetime.
            table = previous;
        }

        lock (_gate)
        {
            // The folders moved while this read was in flight: what it read may be the
            // old evidence, and the peek after the invalidation reads the new.
            if (generation != _generation) return;
            _tables[key] = new Entry(table, _time.GetUtcNow(), Reading: false);
        }

        // Every table read is a new one to draw: the marks are cheap, a stale one is not.
        if (table is not null || previous is not null) Changed?.Invoke();
    }

    private async Task<DevbookTraceTable?> ReadAsync(string? repositoryAlias, CancellationToken cancellationToken)
    {
        var evidence = await _source.PrepareEvidenceAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);
        if (evidence is null) return null;

        // The configured ref is the default branch's: a feature branch publishes to its
        // own `evidence/<branch-slug>` ref, which this store never reads.
        var files = evidence.Files
            .Select(file => file.Replace('\\', '/').Trim('/'))
            .Where(file => string.Equals(Path.GetFileName(file), DevbookTraceTable.FileName, StringComparison.OrdinalIgnoreCase))
            .Select(file => Path.GetFullPath(Path.Combine(evidence.RootPath, file.Replace('/', Path.DirectorySeparatorChar))))
            .Where(full => evidence.Relative(full) is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0) return null;

        await _source.PrepareEvidenceFilesAsync(evidence, files, cancellationToken).ConfigureAwait(false);

        var tables = new List<(DevbookTraceTable Table, string File)>();
        foreach (var file in files)
        {
            if (await DevbookTraceFiles.ReadAsync(file, cancellationToken).ConfigureAwait(false) is { } table) tables.Add((table, file));
        }

        // A table that names a default branch wins; one that names another branch is
        // never the default branch's proof. Among the rest, the latest run.
        var main = tables.Where(entry => DefaultBranches.Contains(entry.Table.Branch ?? "", StringComparer.OrdinalIgnoreCase)).ToList();
        var chosen = (main.Count > 0 ? main : tables.Where(entry => string.IsNullOrWhiteSpace(entry.Table.Branch)).ToList())
            .OrderByDescending(entry => entry.Table.RanAt ?? DateTimeOffset.MinValue)
            .FirstOrDefault();
        if (chosen.Table is null) return null;
        var read = chosen.Table with { EvidenceRef = evidence.Ref };

        // The manifest the table was joined from sits beside it: what the Proof fold
        // lists under a chapter. Fetched only for the table chosen, and only when the
        // evidence lists one there.
        var manifest = Path.Combine(Path.GetDirectoryName(chosen.File)!, DevbookEvidenceManifest.FileName);
        if (!evidence.Files.Any(file => string.Equals(evidence.Relative(manifest), file.Replace('\\', '/').Trim('/'), StringComparison.OrdinalIgnoreCase)))
        {
            return read;
        }

        try
        {
            await _source.PrepareEvidenceFilesAsync(evidence, [manifest], cancellationToken).ConfigureAwait(false);
            return read with { Manifest = await DevbookTraceFiles.ReadManifestAsync(manifest, cancellationToken).ConfigureAwait(false) };
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            // The manifest is what the folds list, not what the marks stand on: a fetch
            // or read that failed keeps the table, and the folds show the trace alone.
            return read;
        }
    }

    private sealed record Entry(DevbookTraceTable? Table, DateTimeOffset ReadAt, bool Reading);
}
