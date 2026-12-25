using Backlog.SharedKernel;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// How a popped-out window reaches the main window's shell: <c>Home</c> attaches itself
/// here, and a <see cref="SurfaceWindow"/>'s <b>Show in main window</b>, or a jump to a
/// surface the catalog cannot show in a window, asks it to show a surface.
/// <para>
/// A singleton, because each window has its own scope and <see cref="ISurfaceNavigator"/>.
/// The page attached last answers: a browser keeps a reloaded tab's old page attached for a
/// while.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0098 §6</remarks>
public sealed class MainWindowSurfaces
{
    private readonly List<Offer> _offers = [];
    private readonly object _gate = new();
    private Waiting? _waiting;

    /// <summary>How long a request waits for a shell that is on its way.</summary>
    private static readonly TimeSpan ShellTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Attach a main window's shell. The returned handle detaches it; a shell that
    /// does not dispose it is a window this class goes on calling into after it is gone.
    /// </summary>
    /// <param name="shell">Shows the surface asked for and answers whether it could.
    /// Invoked off the renderer's synchronisation context, so it marshals onto its
    /// own before it touches component state.</param>
    public IDisposable Attach(Func<SurfaceRequest, Task<bool>> shell)
    {
        ArgumentNullException.ThrowIfNull(shell);

        var offer = new Offer(shell, WayBack: null);
        Waiting? waited;
        lock (_gate)
        {
            _offers.Add(offer);
            waited = _waiting;
            _waiting = null;
        }

        if (waited is not null) _ = DeliverAsync(shell, waited);

        return new Attachment(() => Remove(offer));
    }

    /// <summary>Offers <paramref name="wayBack"/> from a main window whose page may have no
    /// shell, such as Settings: it goes to the shell's page, and is asked for when a surface is
    /// and no shell attached since. The returned handle withdraws the offer.</summary>
    /// <param name="wayBack">Invoked off the page's synchronisation context, so it marshals
    /// onto its own.</param>
    public IDisposable AttachWayBack(Func<Task> wayBack)
    {
        ArgumentNullException.ThrowIfNull(wayBack);

        var offer = new Offer(Shell: null, wayBack);
        lock (_gate)
        {
            _offers.Add(offer);
        }

        return new Attachment(() => Remove(offer));
    }

    /// <summary>Whether a main window's shell is attached to answer.</summary>
    public bool Attached
    {
        get
        {
            lock (_gate)
            {
                return _offers.Exists(offer => offer.Shell is not null);
            }
        }
    }

    /// <summary>Asks the main window to show <paramref name="request"/>'s surface.
    /// Answers false when no main window is there, when it went away meanwhile, or
    /// when its shell cannot show that surface. A main window on a page without a shell goes
    /// back to it first.</summary>
    /// <param name="request">The surface to show, and what of it.</param>
    /// <param name="waits">Whether a main window is on its way, so that a shell is waited for
    /// even while no page of it is there.</param>
    public async Task<bool> ShowAsync(SurfaceRequest request, bool waits = false)
    {
        ArgumentNullException.ThrowIfNull(request);

        Offer? last;
        Waiting? waiting = null;
        lock (_gate)
        {
            last = _offers.Count == 0 ? null : _offers[^1];
            if (last?.Shell is null)
            {
                if (last is null && !waits) return false;

                // The newest request wins, since the main window shows one surface, and what
                // comes of it answers the ones it replaced.
                _waiting = waiting = new Waiting(request, _waiting?.Shown ?? new(TaskCreationOptions.RunContinuationsAsynchronously));
            }
        }

        return waiting is null ? await AskAsync(last!.Shell!, request).ConfigureAwait(false) : await WaitAsync(waiting, last?.WayBack).ConfigureAwait(false);
    }

    private async Task<bool> WaitAsync(Waiting waiting, Func<Task>? wayBack)
    {
        try
        {
            if (wayBack is not null) await wayBack().ConfigureAwait(false);
            return await waiting.Shown.Task.WaitAsync(ShellTimeout).ConfigureAwait(false);
        }
        catch (Exception error) when (error is TimeoutException or ObjectDisposedException or InvalidOperationException)
        {
            // No shell came. One that comes later must not be handed a request already answered.
            lock (_gate)
            {
                if (ReferenceEquals(_waiting, waiting)) _waiting = null;
            }

            return false;
        }
    }

    private static async Task DeliverAsync(Func<SurfaceRequest, Task<bool>> shell, Waiting waiting)
    {
        var asked = AskAsync(shell, waiting.Request);
        await Task.WhenAny(asked).ConfigureAwait(false);
        waiting.Shown.TrySetFromTask(asked);
    }

    private static async Task<bool> AskAsync(Func<SurfaceRequest, Task<bool>> shell, SurfaceRequest request)
    {
        try
        {
            return await shell(request).ConfigureAwait(false);
        }
        catch (Exception error) when (error is ObjectDisposedException or InvalidOperationException)
        {
            // The main window went away between the lookup and the call: nothing
            // showed the surface, which is the answer, not a failure of the caller.
            return false;
        }
    }

    private void Remove(Offer offer)
    {
        lock (_gate)
        {
            _offers.RemoveAll(other => ReferenceEquals(other, offer));
        }
    }

    /// <summary>What a main window's page attached: its shell, or the way back to one.</summary>
    private sealed record Offer(Func<SurfaceRequest, Task<bool>>? Shell, Func<Task>? WayBack);

    /// <summary>A request kept for the shell that attaches next, and what came of it.</summary>
    private sealed record Waiting(SurfaceRequest Request, TaskCompletionSource<bool> Shown);

    private sealed class Attachment(Action detach) : IDisposable
    {
        private bool _detached;

        public void Dispose()
        {
            if (_detached) return;

            _detached = true;
            detach();
        }
    }
}
