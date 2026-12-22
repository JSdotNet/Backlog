using Backlog.Modules.Brain.Storage;
using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Brain.Contracts;
using Backlog.Modules.Devbook.Abstractions;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Brain.FileSystem;

/// <summary>Keeps the Brain's folder watch and its open panels in step with the Brain setting (local ADR 0092 §4, local ADR 0089 §8): once <see cref="Start"/>ed
/// it watches the folder the setting names (<see cref="BrainDatabaseRefresherExtensions.WatchBrain"/>), moves the watch when the setting moves, and tells open
/// panels through <see cref="IDevbookFolderSource.NotifyContentChanged"/> then and after every rebuild. A folder set but not there is looked for again every
/// <see cref="DefaultMissingFolderRetry"/> until it appears.</summary>
/// <remarks>The one place that knows the setting, the folder source and the refresher at once. A panel that throws on the news is logged here, so it fails
/// neither the settings save nor the build. Events arrive off the UI thread. Each head calls <see cref="Start"/> at startup, after the refresher.</remarks>
public sealed partial class BrainFolderWatch : IDisposable
{
    /// <summary>How often a set but missing Brain folder is looked for.</summary>
    public static readonly TimeSpan DefaultMissingFolderRetry = TimeSpan.FromSeconds(30);

    private readonly IBrainSettings _settings;
    private readonly BrainFolderSource _brain;
    private readonly IDevbookDatabaseRefresher _refresher;
    private readonly ILogger _logger;
    private readonly TimeProvider _time;
    private readonly TimeSpan _missingFolderRetry;
    private readonly Lock _gate = new();

    private bool _started;
    private bool _disposed;
    private string? _root;
    private IDisposable? _watch;

    /// <summary>Whether the watched folder existed when the watch began; a watch
    /// on a missing folder sees nothing and is replaced once the folder is
    /// there.</summary>
    private bool _live;
    private ITimer? _retry;

    public BrainFolderWatch(
        IBrainSettings settings,
        BrainFolderSource brain,
        IDevbookDatabaseRefresher refresher,
        ILogger<BrainFolderWatch>? logger = null,
        TimeProvider? time = null,
        TimeSpan? missingFolderRetry = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(refresher);

        _settings = settings;
        _brain = brain;
        _refresher = refresher;
        _logger = logger ?? NullLogger<BrainFolderWatch>.Instance;
        _time = time ?? TimeProvider.System;
        _missingFolderRetry = missingFolderRetry ?? DefaultMissingFolderRetry;
    }

    /// <summary>The folder being watched now, or null.</summary>
    public string? WatchedRoot
    {
        get
        {
            lock (_gate) return _root;
        }
    }

    /// <summary>Watches the folder the setting names now, and follows the setting
    /// from here on. A second call does nothing.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_started || _disposed) return;
            _started = true;

            _settings.Changed += OnSettingChanged;
            _refresher.Rebuilt += OnRebuilt;
            Repoint();
        }
    }

    private void OnSettingChanged()
    {
        lock (_gate)
        {
            if (_disposed) return;
            Repoint();
        }

        // Outside the lock: a subscriber that reloads may ask the source, and the
        // source asks nothing of this.
        NotifyPanels();
    }

    private void OnRebuilt(string root)
    {
        bool ours;
        lock (_gate)
        {
            ours = !_disposed && _root is not null && SameFolder(root, _root);
        }

        if (ours) NotifyPanels();
    }

    private void OnRetry()
    {
        lock (_gate)
        {
            if (_disposed || _root is null || _live || !Directory.Exists(_root)) return;
            Repoint();
        }

        NotifyPanels();
    }

    private void NotifyPanels()
    {
        try
        {
            _brain.NotifyContentChanged();
        }
        catch (Exception exception)
        {
            PanelReloadFailed(_logger, exception);
        }
    }

    /// <summary>Under <see cref="_gate"/>: the watch moved to the folder the
    /// source answers now, or stopped when it answers none; restarted when the
    /// folder it watched was missing and is there now.</summary>
    private void Repoint()
    {
        var root = _brain.BrainRoot;
        if (_watch is not null && _live && root is not null && SameFolder(root, _root!)) return;

        _retry?.Dispose();
        _retry = null;
        _watch?.Dispose();
        _watch = null;
        _root = null;
        _live = false;

        if (root is null) return;

        _live = Directory.Exists(root);
        _watch = _refresher.WatchBrain(root);
        _root = root;

        if (!_live)
        {
            _retry = _time.CreateTimer(_ => OnRetry(), null, _missingFolderRetry, _missingFolderRetry);
        }
    }

    /// <summary>Whether two spellings name one folder, by the normalization the
    /// refresher keys its watches and databases on — so this and the refresher
    /// cannot disagree about which Brain a rebuild was for. Case is ignored, as it
    /// was before, on every platform: a case-insensitive file system off Windows
    /// keeps one folder one folder.</summary>
    private static bool SameFolder(string left, string right) =>
        DevbookDatabaseLocation.NormalizedRoot(left) is { } normalized
        && string.Equals(normalized, DevbookDatabaseLocation.NormalizedRoot(right), StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;

            if (_started)
            {
                _settings.Changed -= OnSettingChanged;
                _refresher.Rebuilt -= OnRebuilt;
            }

            _retry?.Dispose();
            _retry = null;
            _watch?.Dispose();
            _watch = null;
            _root = null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A Devbook panel failed while reloading after the Brain changed.")]
    private static partial void PanelReloadFailed(ILogger logger, Exception exception);
}
