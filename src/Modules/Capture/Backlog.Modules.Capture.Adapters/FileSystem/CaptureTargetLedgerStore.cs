using System.Text.Json;

using Backlog.Modules.Capture.Abstractions;
using Backlog.Modules.Capture.Abstractions.Services;
using Backlog.SharedKernel.Storage;

namespace Backlog.Modules.Capture.Adapters.FileSystem;

/// <summary>
/// Keeps, per monitored target, the entries a capture run passed over, in <c>capture-targets.json</c>.
/// Never trimmed, since the run reads it back. Recording never throws, as with
/// <see cref="CaptureRunLogStore"/>: a refused write costs a second first look after a restart.
/// </summary>
/// <remarks>Term: .devbook/domain/capture/context.md#capture-sources</remarks>
public sealed class CaptureTargetLedgerStore : ICaptureTargetLedger
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly JsonFileStore<LedgerDto> _file;
    private readonly object _gate = new();
    private readonly Dictionary<(CaptureSourceKind Kind, string Target), HashSet<Guid>> _targets;

    public CaptureTargetLedgerStore()
        : this(AppDataPaths.Shared("capture-targets.json"))
    {
    }

    /// <summary>Names the ledger file separately from the per-user location,
    /// for the reason <see cref="CaptureSourcesSettingsStore(string)"/> does.</summary>
    public CaptureTargetLedgerStore(string path)
    {
        _file = new JsonFileStore<LedgerDto>(path, JsonOptions);

        _targets = Read();
    }

    public IReadOnlySet<Guid>? PassedOverAt(CaptureSourceKind kind, string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);

        lock (_gate)
        {
            return _targets.TryGetValue(Key(kind, target), out var ids) ? new HashSet<Guid>(ids) : null;
        }
    }

    public void Record(CaptureSourceKind kind, string target, IReadOnlyCollection<Guid> passedOver)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        ArgumentNullException.ThrowIfNull(passedOver);

        lock (_gate)
        {
            _targets[Key(kind, target)] = [.. passedOver];
            Save();
        }
    }

    /// <summary>A target as the reader typed it, trimmed. Case is kept: a URL
    /// path is case-sensitive, so <c>/Blog</c> and <c>/blog</c> are two targets.</summary>
    private static (CaptureSourceKind, string) Key(CaptureSourceKind kind, string target) =>
        (kind, target.Trim());

    // A refused write is kept for this session; only its surviving a restart is lost.
    private void Save() =>
        _file.TrySave(new LedgerDto
        {
            Targets = [.. _targets.Select(pair => new TargetDto
            {
                Kind = CaptureSourceKinds.Slug(pair.Key.Kind),
                Target = pair.Key.Target,
                PassedOver = [.. pair.Value]
            })]
        });

    private Dictionary<(CaptureSourceKind Kind, string Target), HashSet<Guid>> Read()
    {
        var targets = new Dictionary<(CaptureSourceKind Kind, string Target), HashSet<Guid>>();

        // A corrupt or unreachable ledger must never stop the app from opening.
        // What it costs is a first look at every target again.
        if (_file.Load() is not { } dto) return targets;

        foreach (var target in dto.Targets)
        {
            // A kind nobody can read is dropped rather than guessed at.
            if (!CaptureSourceKinds.TryParse(target.Kind, out var kind)) continue;
            if (string.IsNullOrWhiteSpace(target.Target)) continue;

            targets[Key(kind, target.Target)] = [.. target.PassedOver];
        }

        return targets;
    }

    private sealed class LedgerDto
    {
        public List<TargetDto> Targets { get; init; } = [];
    }

    private sealed class TargetDto
    {
        public string Kind { get; init; } = string.Empty;

        public string Target { get; init; } = string.Empty;

        public List<Guid> PassedOver { get; init; } = [];
    }
}
