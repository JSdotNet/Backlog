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

    /// <summary>How many loads in a row may end without the page reporting before the window gives up on it.</summary>
    private const int FailureLimit = 2;

    private long? _waitingSince;
    private int _failures;
    private bool _reported;
    private bool _inProcess;

    /// <summary>The port the page was last loaded from, or null while none is.</summary>
    public int? Port { get; private set; }

    /// <summary>How much of <see cref="WaitLimit"/> is left; zero while the window does not wait.</summary>
    public TimeSpan WaitLeft => _waitingSince is { } since && clock.GetElapsedTime(since) is var waited && waited < WaitLimit
        ? WaitLimit - waited
        : TimeSpan.Zero;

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
            _reported = false;
            return ServedWindowStep.Load;
        }

        Port = null;
        if (listener.Unavailable is not null) return GiveUp();

        _waitingSince ??= clock.GetTimestamp();
        return WaitLeft > TimeSpan.Zero ? ServedWindowStep.Wait : GiveUp();
    }

    /// <summary>The page asked to be loaded again, or for another address of the listener's. A page
    /// that asks before it reported what it shows has failed, or one that reloads itself as it starts
    /// would go round for ever.</summary>
    public ServedWindowStep LoadAgain() => _reported ? LookAfresh() : Failed();

    /// <summary>The page did not load, or its process ended.</summary>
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
