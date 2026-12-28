using Backlog.SharedKernel;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// How a popped-out window reaches the main window's shell: <c>Home</c> attaches itself
/// here, and a <see cref="SurfaceWindow"/>'s <b>Show in main window</b>, or a jump to a
/// surface the catalog cannot show in a window, asks it to show a surface.
/// A window sends the main window to a page without a shell, such as Settings, through the offer
/// of its layout.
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
    private Waiting<SurfaceRequest>? _waiting;
    private Waiting<string>? _waitingAddress;

    /// <summary>The address of the shell's page.</summary>
    private const string ShellAddress = "/";

    /// <summary>How long a request waits for a main window that is on its way.</summary>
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

        var offer = new Offer(shell, GoTo: null);
        Waiting<SurfaceRequest>? waited;
        lock (_gate)
        {
            _offers.Add(offer);
            waited = _waiting;
            _waiting = null;
        }

        if (waited is not null) _ = DeliverAsync(shell, waited);

        return new Attachment(() => Remove(offer));
    }

    /// <summary>Offers <paramref name="goTo"/> from a main window whose page may have no
    /// shell, such as Settings: it goes to an address of that window. The shell's page is asked
    /// of it when a surface is and no shell attached since. The returned handle withdraws the
    /// offer.</summary>
    /// <param name="goTo">Handed the address. Invoked off the page's synchronisation context, so
    /// it marshals onto its own.</param>
    public IDisposable AttachPage(Func<string, Task> goTo)
    {
        ArgumentNullException.ThrowIfNull(goTo);

        var offer = new Offer(Shell: null, async address =>
        {
            await goTo(address).ConfigureAwait(false);
            return true;
        });
        Waiting<string>? waited;
        lock (_gate)
        {
            _offers.Add(offer);
            waited = _waitingAddress;
            _waitingAddress = null;
        }

        if (waited is not null) _ = DeliverAsync(offer.GoTo!, waited);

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

    /// <summary>Whether a main window's page is there to go to an address.</summary>
    public bool PageAttached
    {
        get
        {
            lock (_gate)
            {
                return _offers.Exists(offer => offer.GoTo is not null);
            }
        }
    }

    /// <summary>Sends the main window to <paramref name="address"/>. Answers false when no main
    /// window is there, or when it went away meanwhile.</summary>
    /// <param name="address">An address of the app, relative to its base.</param>
    /// <param name="waits">Whether a main window is on its way, so that its page is waited for
    /// while none is there.</param>
    public async Task<bool> GoToAsync(string address, bool waits = false)
    {
        ArgumentNullException.ThrowIfNull(address);

        Func<string, Task<bool>>? goTo;
        Waiting<string>? waiting = null;
        lock (_gate)
        {
            goTo = _offers.FindLast(offer => offer.GoTo is not null)?.GoTo;
            if (goTo is null)
            {
                if (!waits) return false;

                // The newest address wins, as the newest request does in ShowAsync.
                _waitingAddress = waiting = new(address, _waitingAddress?.Answer ?? new(TaskCreationOptions.RunContinuationsAsynchronously));
            }
        }

        return waiting is null ? await AskAsync(goTo!, address).ConfigureAwait(false) : await WaitAsync(waiting).ConfigureAwait(false);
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
        Waiting<SurfaceRequest>? waiting = null;
        lock (_gate)
        {
            last = _offers.Count == 0 ? null : _offers[^1];
            if (last?.Shell is null)
            {
                if (last is null && !waits) return false;

                // The newest request wins, since the main window shows one surface, and what
                // comes of it answers the ones it replaced.
                _waiting = waiting = new(request, _waiting?.Answer ?? new(TaskCreationOptions.RunContinuationsAsynchronously));
            }
        }

        return waiting is null ? await AskAsync(last!.Shell!, request).ConfigureAwait(false) : await WaitAsync(waiting, last?.GoTo).ConfigureAwait(false);
    }

    /// <param name="goTo">Brings back the shell's page first, where the main window is on another.</param>
    private async Task<bool> WaitAsync<T>(Waiting<T> waiting, Func<string, Task<bool>>? goTo = null)
    {
        try
        {
            if (goTo is not null) await goTo(ShellAddress).ConfigureAwait(false);
            return await waiting.Answer.Task.WaitAsync(ShellTimeout).ConfigureAwait(false);
        }
        catch (Exception error) when (error is TimeoutException or ObjectDisposedException or InvalidOperationException)
        {
            // Nothing came. A page that comes later must not be handed a request already answered.
            lock (_gate)
            {
                if (ReferenceEquals(_waiting, waiting)) _waiting = null;
                if (ReferenceEquals(_waitingAddress, waiting)) _waitingAddress = null;
            }

            return false;
        }
    }

    private static async Task DeliverAsync<T>(Func<T, Task<bool>> page, Waiting<T> waiting)
    {
        var asked = AskAsync(page, waiting.Asked);
        await Task.WhenAny(asked).ConfigureAwait(false);
        waiting.Answer.TrySetFromTask(asked);
    }

    private static async Task<bool> AskAsync<T>(Func<T, Task<bool>> page, T asked)
    {
        try
        {
            return await page(asked).ConfigureAwait(false);
        }
        catch (Exception error) when (error is ObjectDisposedException or InvalidOperationException)
        {
            // The main window went away between the lookup and the call: nothing
            // came of it, which is the answer, not a failure of the caller.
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

    /// <summary>What a main window's page attached: its shell, or the way to an address.</summary>
    private sealed record Offer(Func<SurfaceRequest, Task<bool>>? Shell, Func<string, Task<bool>>? GoTo);

    /// <summary>What is kept for the page that attaches next, and what came of it.</summary>
    private sealed record Waiting<T>(T Asked, TaskCompletionSource<bool> Answer);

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
