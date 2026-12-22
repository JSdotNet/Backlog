using System.Globalization;
using System.Text;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem.Scenarios;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// Each repository's Quality tab reading, kept so a return to the tab reads no claim
/// again. A kept reading stands while the trace it was joined with (its ref, commit and
/// run) and every file it read (<see cref="DevbookQualityReading.Sources"/>) are as they
/// were; the folder source moving or the journeys catalog dropping forgets them all.
/// </summary>
public sealed class DevbookQualityStore : IDisposable
{
    /// <summary>Reads one repository's claims: <see cref="DevbookQualityReading.Read"/>,
    /// or a test's counting wrapper.</summary>
    internal delegate DevbookQualityReading Reader(
        DomainDevbookView view,
        DevbookTraceTable? trace,
        DevbookScenarioCatalog? catalog,
        IReadOnlyList<DevbookFolderSetting>? folders);

    private readonly DomainDevbookStore _store;
    private readonly DevbookTraceStore? _traces;
    private readonly DevbookScenarioStore? _scenarios;
    private readonly IDevbookFolderSource? _folders;
    private readonly Reader _read;

    private readonly Lock _gate = new();
    private long _generation;
    private readonly Dictionary<string, Entry> _readings = new(StringComparer.OrdinalIgnoreCase);

    public DevbookQualityStore(
        DomainDevbookStore store,
        DevbookTraceStore? traces = null,
        DevbookScenarioStore? scenarios = null,
        IDevbookFolderSource? folders = null)
        : this(store, traces, scenarios, folders, DevbookQualityReading.Read)
    {
    }

    internal DevbookQualityStore(
        DomainDevbookStore store,
        DevbookTraceStore? traces,
        DevbookScenarioStore? scenarios,
        IDevbookFolderSource? folders,
        Reader read)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _traces = traces;
        _scenarios = scenarios;
        _folders = folders;
        _read = read ?? throw new ArgumentNullException(nameof(read));

        if (_folders is not null) _folders.Changed += Invalidate;
        if (_scenarios is not null) _scenarios.Changed += Invalidate;
        if (_traces is not null) _traces.Changed += OnTraceChanged;
    }

    /// <summary>Raised when a kept reading may no longer stand, so an open tab asks again.</summary>
    public event Action? Changed;

    /// <summary>Forgets every reading; the next ask reads the claims again.</summary>
    public void Invalidate()
    {
        lock (_gate)
        {
            _generation++;
            _readings.Clear();
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// The repository's reading paired with its domain view's error, null when the view
    /// is ready: the kept one when its trace and files are unchanged, else a fresh read,
    /// done off the calling thread and kept.
    /// </summary>
    public async Task<(DevbookQualityReading Reading, string? Error)> LoadAsync(string? repositoryAlias, CancellationToken cancellationToken = default)
    {
        long generation;
        lock (_gate) generation = _generation;

        var trace = _traces is null ? null : await _traces.GetAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);
        var view = await _store.LoadAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);
        var error = view.IsReady ? null : view.Error;

        var key = repositoryAlias ?? string.Empty;
        var stamp = await Task.Run(() => Stamp(view, trace), cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            if (_readings.TryGetValue(key, out var kept) && string.Equals(kept.Stamp, stamp, StringComparison.Ordinal)) return (kept.Reading, error);
        }

        var catalog = _scenarios is null ? null : await _scenarios.LoadAsync(repositoryAlias, cancellationToken).ConfigureAwait(false);
        var folders = _folders?.Folders(repositoryAlias);
        var reading = await Task.Run(() => _read(view, trace, catalog, folders), cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            // The folders moved while this read was in flight: keep nothing, the next ask reads the new.
            if (generation == _generation) _readings[key] = new Entry(stamp, reading);
        }

        return (reading, error);
    }

    public void Dispose()
    {
        if (_folders is not null) _folders.Changed -= Invalidate;
        if (_scenarios is not null) _scenarios.Changed -= Invalidate;
        if (_traces is not null) _traces.Changed -= OnTraceChanged;
    }

    /// <summary>A trace read is not a trace changed: the stamp tells on the next ask, so
    /// this only tells an open tab to ask.</summary>
    private void OnTraceChanged() => Changed?.Invoke();

    /// <summary>What a kept reading stands on: the view's folder and branch, the trace's
    /// ref, commit, run and sizes, and each source file's size and write time.</summary>
    private static string Stamp(DomainDevbookView view, DevbookTraceTable? trace)
    {
        var stamp = new StringBuilder()
            .Append(view.RootPath).Append('|').Append(view.Branch).Append('|').Append(view.Error).Append('\n')
            .Append(trace is null
                ? "no trace"
                : string.Create(CultureInfo.InvariantCulture, $"{trace.EvidenceRef}|{trace.Commit}|{trace.RanAt:O}|{trace.TestingLevel}|{trace.Rows.Count}|{trace.Manifest?.Items.Count}"))
            .Append('\n');

        foreach (var path in DevbookQualityReading.Sources(view))
        {
            stamp.Append(path).Append('|');
            try
            {
                var file = new FileInfo(path);
                stamp.Append(file.Exists ? string.Create(CultureInfo.InvariantCulture, $"{file.Length}|{file.LastWriteTimeUtc.Ticks}") : "-");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // Unstampable is unlike any stamp, so the reading is read again next time.
                stamp.Append(Guid.NewGuid());
            }

            stamp.Append('\n');
        }

        return stamp.ToString();
    }

    private sealed record Entry(string Stamp, DevbookQualityReading Reading);
}
