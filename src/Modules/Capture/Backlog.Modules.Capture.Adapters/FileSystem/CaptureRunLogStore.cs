using System.Text.Json;

using Backlog.Modules.Capture.Abstractions;
using Backlog.Modules.Capture.Abstractions.DataTransferObjects;
using Backlog.Modules.Capture.Abstractions.Services;
using Backlog.SharedKernel.Storage;

namespace Backlog.Modules.Capture.Adapters.FileSystem;

/// <summary>
/// Keeps the last <see cref="MaxEntriesPerSource"/> runs per source, newest first, in
/// <c>capture-runs.json</c>. Recording never throws: the in-memory log is updated first, so a refused
/// write loses only the line surviving a restart.
/// </summary>
/// <remarks>Term: .devbook/domain/capture/context.md#capture-sources</remarks>
public sealed class CaptureRunLogStore : ICaptureRunLog
{
    /// <summary>How many runs a source keeps. Fifty is a few weeks of pressing
    /// the button daily and still a file a person can read.</summary>
    public const int MaxEntriesPerSource = 50;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly JsonFileStore<CaptureRunsDto> _file;
    private readonly object _gate = new();

    /// <summary>Newest first, per kind. Only kinds a run has looked at have
    /// a key.</summary>
    private Dictionary<CaptureSourceKind, List<CaptureRunLogEntry>> _entries;

    public CaptureRunLogStore()
        : this(AppDataPaths.Shared("capture-runs.json"))
    {
    }

    /// <summary>Names the log file separately from the per-user location, for
    /// the reason <see cref="CaptureSourcesSettingsStore(string)"/> does.</summary>
    public CaptureRunLogStore(string path)
    {
        _file = new JsonFileStore<CaptureRunsDto>(path, JsonOptions);

        _entries = Read();
    }

    public event Action? Changed;

    public CaptureRunLogEntry? LastRunFor(CaptureSourceKind kind)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(kind, out var entries) && entries.Count > 0 ? entries[0] : null;
        }
    }

    public IReadOnlyList<CaptureRunLogEntry> EntriesFor(CaptureSourceKind kind)
    {
        lock (_gate)
        {
            return _entries.TryGetValue(kind, out var entries) ? [.. entries] : [];
        }
    }

    public void Record(CaptureRunResultDto run)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run.Sources.Count > 0)
        {
            lock (_gate)
            {
                foreach (var source in run.Sources)
                {
                    if (!_entries.TryGetValue(source.Kind, out var entries))
                    {
                        entries = [];
                        _entries[source.Kind] = entries;
                    }

                    entries.Insert(0, new CaptureRunLogEntry(run.RanAt, source.NewItems, source.Message));

                    if (entries.Count > MaxEntriesPerSource)
                    {
                        entries.RemoveRange(MaxEntriesPerSource, entries.Count - MaxEntriesPerSource);
                    }
                }

                Save();
            }
        }

        Changed?.Invoke();
    }

    // A refused write leaves the line on screen for this session; only its surviving
    // a restart is lost, and that is not the run's failure to report.
    private void Save() =>
        _file.TrySave(new CaptureRunsDto
        {
            Sources = [.. _entries.Select(pair => new SourceRunsDto
            {
                Kind = CaptureSourceKinds.Slug(pair.Key),
                Runs = [.. pair.Value.Select(entry => new RunDto
                {
                    RanAt = entry.RanAt,
                    NewItems = entry.NewItems,
                    Message = entry.Message
                })]
            })]
        });

    private Dictionary<CaptureSourceKind, List<CaptureRunLogEntry>> Read()
    {
        // A corrupt or unreachable log must never stop the app from
        // opening — fall back to nothing remembered.
        if (_file.Load() is not { } dto) return [];

        var entries = new Dictionary<CaptureSourceKind, List<CaptureRunLogEntry>>();

        foreach (var source in dto.Sources)
        {
            // A kind nobody can read is dropped rather than guessed at.
            if (!CaptureSourceKinds.TryParse(source.Kind, out var kind)) continue;
            if (entries.ContainsKey(kind)) continue;

            entries[kind] = [.. source.Runs
                .Select(run => new CaptureRunLogEntry(run.RanAt, run.NewItems, run.Message ?? string.Empty))
                .Take(MaxEntriesPerSource)];
        }

        return entries;
    }

    private sealed class CaptureRunsDto
    {
        public List<SourceRunsDto> Sources { get; init; } = [];
    }

    private sealed class SourceRunsDto
    {
        public string Kind { get; init; } = string.Empty;

        public List<RunDto> Runs { get; init; } = [];
    }

    private sealed class RunDto
    {
        public DateTimeOffset RanAt { get; init; }

        public int NewItems { get; init; }

        public string? Message { get; init; }
    }
}
