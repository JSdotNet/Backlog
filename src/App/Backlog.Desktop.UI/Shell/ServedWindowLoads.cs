using Backlog.SharedKernel.Mcp;

namespace Backlog.Desktop.UI.Shell;

/// <summary>What a window of a served surface does next (<see cref="ServedWindowLoads"/>).</summary>
public enum ServedWindowStep
{
    /// <summary>Stay as it is.</summary>
    Keep,

    /// <summary>Show that it is loading, and look again when <see cref="ServedWindowLoads.WaitLeft"/> is over.</summary>
    Wait,

    /// <summary>Load the served page from <see cref="ServedWindowLoads.Port"/>, on what the window last reported.</summary>
    Load,

    /// <summary>Show the same surface in process. The window stays so until it closes.</summary>
    ShowInProcess,
}

/// <summary>
/// Decides whether one window shows the page the loopback listener serves, waits for the listener,
/// or shows its surface in process. The head only carries the answer out.
/// </summary>
/// <remarks>Decision: local ADR 0098 §10. Not thread-safe: asked on the window's own thread.</remarks>
public sealed class ServedWindowLoads(IMcpEndpointSource listener, TimeProvider clock)
{
    /// <summary>The longest a window waits for a listener that has neither a port nor a reason.</summary>
    public static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    /// <summary>The longest a page may take to report what it shows once its document loaded.</summary>
    public static readonly TimeSpan ReportLimit = TimeSpan.FromSeconds(10);

    /// <summary>Two process ends no further apart than this show the surface in process, whatever the
    /// page reported in between: a page may report first and then end its process as it draws.</summary>
    public static readonly TimeSpan ProcessEndsApart = TimeSpan.FromMinutes(1);

    /// <summary>How many loads in a row may end without the page reporting before the window gives up on it.</summary>
    private const int FailureLimit = 2;

    /// <summary>How many loads in a row a held-back reload may break off before the window stops loading
    /// at once and waits for the report instead.</summary>
    private const int BrokenOffLimit = 10;

    private long? _waitingSince;
    private long? _loadedAt;
    private long? _processEndedAt;
    private int _failures;
    private int _brokenOff;
    private bool _reloadHeldBack;
    private bool _reported;
    private bool _inProcess;

    /// <summary>The port the page was last loaded from, or null while none is.</summary>
    public int? Port { get; private set; }

    /// <summary>How much of <see cref="WaitLimit"/> is left; zero while the window does not wait.</summary>
    public TimeSpan WaitLeft => _waitingSince is { } since && clock.GetElapsedTime(since) is var waited && waited < WaitLimit
        ? WaitLimit - waited
        : TimeSpan.Zero;

    /// <summary>How much of <see cref="ReportLimit"/> is left, zero once it is over; null while no
    /// loaded page has a report to make.</summary>
    public TimeSpan? ReportLeft
    {
        get
        {
            if (Port is null || _reported || _loadedAt is not { } since) return null;

            var taken = clock.GetElapsedTime(since);
            return taken < ReportLimit ? ReportLimit - taken : TimeSpan.Zero;
        }
    }

    /// <summary>Reads the listener as it is now: at the start, when it changed, and when a wait is over.</summary>
    public ServedWindowStep Look()
    {
        if (_inProcess) return ServedWindowStep.Keep;

        // The address first: the listener writes its properties one by one, and it is the last
        // to be set, so an address it has not written yet reads as undecided.
        if (listener.Endpoint is { } endpoint)
        {
            if (Port == endpoint.Port) return ServedWindowStep.Keep;

            Port = endpoint.Port;
            _waitingSince = null;
            _loadedAt = null;
            _reported = false;
            _reloadHeldBack = false;
            return ServedWindowStep.Load;
        }

        Port = null;
        if (listener.Unavailable is not null) return GiveUp();

        _waitingSince ??= clock.GetTimestamp();
        return WaitLeft > TimeSpan.Zero ? ServedWindowStep.Wait : GiveUp();
    }

    /// <summary>The page is reloaded, by the person or by itself. Until it reported what it shows, the
    /// load under way goes on: a reload pressed again and again costs nothing, and a page that reloads
    /// itself as it starts runs into <see cref="ReportLimit"/> instead of going round for ever.</summary>
    public ServedWindowStep LoadAgain()
    {
        if (_reported || Port is null) return LookAfresh();

        _reloadHeldBack = true;
        return ServedWindowStep.Keep;
    }

    /// <summary>The page goes to another window address. Before it reported, that counts as a failed
    /// load.</summary>
    public ServedWindowStep LoadLink() => _reported ? LookAfresh() : Failed();

    /// <summary>The web view broke the load off. A reload held back does that, though it is cancelled,
    /// so the page is loaded again at once and nothing failed.</summary>
    /// <param name="connectionLost">Whether the connection ended, rather than the load being cancelled.
    /// With no reload held back, that is a failed load.</param>
    public ServedWindowStep BrokenOff(bool connectionLost)
    {
        if (_inProcess || Port is null) return Look();

        if (_reloadHeldBack && _reported) return ServedWindowStep.Keep;
        if (_reloadHeldBack && _brokenOff < BrokenOffLimit)
        {
            _brokenOff++;
            return LookAfresh();
        }

        if (!_reloadHeldBack && connectionLost) return Failed();

        Loaded();
        return ServedWindowStep.Keep;
    }

    /// <summary>The page's document loaded, so its report is due. Nothing changes when it made one already.</summary>
    public void Loaded() => _loadedAt ??= clock.GetTimestamp();

    /// <summary>Asked when <see cref="ReportLeft"/> is over: a page that still reported nothing has failed.</summary>
    public ServedWindowStep CheckReport() => ReportLeft == TimeSpan.Zero ? Failed() : ServedWindowStep.Keep;

    /// <summary>The browser or renderer process the page ran in ended.</summary>
    public ServedWindowStep ProcessEnded()
    {
        if (_inProcess) return ServedWindowStep.Keep;

        var again = _processEndedAt is { } before && clock.GetElapsedTime(before) <= ProcessEndsApart;
        _processEndedAt = clock.GetTimestamp();
        return again ? GiveUp() : Failed();
    }

    /// <summary>The page did not load.</summary>
    public ServedWindowStep Failed()
    {
        // No load is under way while the window waits, so none failed.
        if (_inProcess || Port is null) return Look();

        return ++_failures < FailureLimit ? LookAfresh() : GiveUp();
    }

    /// <summary>The page reported what it shows.</summary>
    public void Reported()
    {
        _reported = true;
        _failures = 0;
        _brokenOff = 0;
    }

    private ServedWindowStep LookAfresh()
    {
        Port = null;
        return Look();
    }

    private ServedWindowStep GiveUp()
    {
        _inProcess = true;
        _waitingSince = null;
        Port = null;
        return ServedWindowStep.ShowInProcess;
    }
}
