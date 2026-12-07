using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// Each repository's trace table as its evidence source published it: the
/// <c>trace.json</c> devbook's check writes beside a run's manifest, read off the
/// evidence ref (<see cref="DevbookEvidence"/>) and kept, so every heading of every
/// pane asks one table rather than the disk.
/// <para>
/// The heading adornment is drawn synchronously, so <see cref="Peek"/> answers from
/// what is kept and starts a read when nothing is, raising <see cref="Changed"/> once
/// a table arrives so the panes redraw with their marks. A repository with no evidence
/// ref, or one whose evidence holds no table, keeps null: no mark, nothing else
/// changed. Where the evidence holds more than one run's table the latest run wins.
/// </para>
/// </summary>
public sealed class DevbookTraceStore
{
    /// <summary>How long a kept answer stands before a peek reads the evidence again.
    /// The source itself re-reads its head at most once per recheck interval, so this
    /// only bounds how stale a long-open pane can get.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly IDevbookFolderSource _source;
    private readonly TimeProvider _time;
    private const string BranchesFolder = "branches";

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

        // A run published for another branch is that branch's proof, never the default
        // branch's: devbook's layout keeps those under `branches/`.
        var files = evidence.Files
            .Select(file => file.Replace('\\', '/').Trim('/'))
            .Where(file => string.Equals(Path.GetFileName(file), DevbookTraceTable.FileName, StringComparison.OrdinalIgnoreCase))
            .Where(file => !file.Split('/').Contains(BranchesFolder, StringComparer.OrdinalIgnoreCase))
            .Select(file => Path.GetFullPath(Path.Combine(evidence.RootPath, file.Replace('/', Path.DirectorySeparatorChar))))
            .Where(full => evidence.Relative(full) is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0) return null;

        await _source.PrepareEvidenceFilesAsync(evidence, files, cancellationToken).ConfigureAwait(false);

        var tables = new List<DevbookTraceTable>();
        foreach (var file in files)
        {
            if (await DevbookTraceFiles.ReadAsync(file, cancellationToken).ConfigureAwait(false) is { } table) tables.Add(table);
        }

        // A table that names a default branch wins; one that names another branch is
        // never the default branch's proof. Among the rest, the latest run.
        var main = tables.Where(table => DefaultBranches.Contains(table.Branch ?? "", StringComparer.OrdinalIgnoreCase)).ToList();
        return (main.Count > 0 ? main : tables.Where(table => string.IsNullOrWhiteSpace(table.Branch)).ToList())
            .OrderByDescending(table => table.RanAt ?? DateTimeOffset.MinValue)
            .FirstOrDefault();
    }

    private sealed record Entry(DevbookTraceTable? Table, DateTimeOffset ReadAt, bool Reading);
}
