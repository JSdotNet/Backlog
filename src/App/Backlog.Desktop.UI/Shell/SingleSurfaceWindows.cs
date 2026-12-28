using Backlog.SharedKernel;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// Which open window shows a surface that has one window, and the way to ask the page in it
/// to show something else. Kept apart from the head's own windows, which no test can open.
/// </summary>
/// <remarks>Decision: local ADR 0098 §6</remarks>
public sealed class SingleSurfaceWindows
{
    private readonly object _gate = new();
    private readonly Dictionary<string, string> _showing = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Func<SurfaceRequest, Task>> _pages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SurfaceRequest> _waiting = new(StringComparer.Ordinal);

    /// <summary>Raised when a window came to show another surface, or one that showed a surface
    /// went; on the thread that said so, and never under the gate.</summary>
    public event Action? Changed;

    /// <summary>The window <paramref name="windowKey"/> names shows
    /// <paramref name="surfaceId"/> now.</summary>
    public void Showing(string windowKey, string surfaceId)
    {
        bool turned;
        lock (_gate)
        {
            turned = !string.Equals(_showing.GetValueOrDefault(windowKey), surfaceId, StringComparison.Ordinal);
            _showing[windowKey] = surfaceId;
        }

        if (turned) Changed?.Invoke();
    }

    /// <summary>The key of an open window that shows <paramref name="surfaceId"/>, whatever
    /// it shows of it, or null when none does.</summary>
    public string? KeyOf(string surfaceId)
    {
        lock (_gate)
        {
            return _showing.FirstOrDefault(pair => string.Equals(pair.Value, surfaceId, StringComparison.Ordinal)).Key;
        }
    }

    /// <summary>The page in the window <paramref name="windowKey"/> names is there, and is
    /// handed the request that waited for it. The returned handle detaches it.</summary>
    /// <param name="windowKey">The window the page is in.</param>
    /// <param name="show">Shows a request, marshalling onto the page's own context.</param>
    public IDisposable Attach(string windowKey, Func<SurfaceRequest, Task> show)
    {
        ArgumentNullException.ThrowIfNull(show);

        SurfaceRequest? waited;
        lock (_gate)
        {
            _pages[windowKey] = show;
            _waiting.Remove(windowKey, out waited);
        }

        if (waited is not null) _ = DeliverAsync(show, waited);

        return new Attachment(this, windowKey, show);
    }

    /// <summary>Asks the page in the window <paramref name="windowKey"/> names to show
    /// <paramref name="request"/>. Until a page attaches the newest request waits for it.</summary>
    public Task AskAsync(string windowKey, SurfaceRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        Func<SurfaceRequest, Task>? show;
        lock (_gate)
        {
            if (!_pages.TryGetValue(windowKey, out show)) _waiting[windowKey] = request;
        }

        return show is null ? Task.CompletedTask : DeliverAsync(show, request);
    }

    /// <summary>The page in the window <paramref name="windowKey"/> names went and the window did
    /// not, as when it loads again: a request made from now on waits for the next page.</summary>
    public void PageWent(string windowKey)
    {
        lock (_gate)
        {
            _pages.Remove(windowKey);
        }
    }

    /// <summary>Drops the window <paramref name="windowKey"/> names, which closed.</summary>
    public void Forget(string windowKey)
    {
        bool showed;
        lock (_gate)
        {
            showed = _showing.Remove(windowKey);
            _pages.Remove(windowKey);
            _waiting.Remove(windowKey);
        }

        if (showed) Changed?.Invoke();
    }

    // Never under the gate: the page may report what it shows while it is asked.
    private static async Task DeliverAsync(Func<SurfaceRequest, Task> show, SurfaceRequest request)
    {
        try
        {
            await show(request).ConfigureAwait(false);
        }
        catch (Exception error) when (error is ObjectDisposedException or InvalidOperationException)
        {
            // The page went away between the lookup and the call; its window is closing.
        }
    }

    private sealed class Attachment(SingleSurfaceWindows owner, string windowKey, Func<SurfaceRequest, Task> show) : IDisposable
    {
        public void Dispose()
        {
            lock (owner._gate)
            {
                // A page that replaced this one in the window stays attached.
                if (owner._pages.TryGetValue(windowKey, out var current) && ReferenceEquals(current, show)) owner._pages.Remove(windowKey);
            }
        }
    }
}
