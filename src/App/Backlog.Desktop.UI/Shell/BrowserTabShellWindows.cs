using Backlog.SharedKernel;
using Microsoft.JSInterop;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// <see cref="IShellWindows"/> for a surface served as a web page: a pop-out opens
/// <c>/window/{surfaceId}</c> in a new tab, and a window's title and close are its tab's.
/// The window keys passed in are ignored: a circuit is one tab. A tab is never reopened at
/// start nor kept on top. Scoped, one per circuit, for its <see cref="IJSRuntime"/>; every
/// call that answers nothing is fire and forget, as a prerendering page or a closed
/// tab has no browser to speak to.
/// </summary>
/// <remarks>Decision: local ADR 0098 §10</remarks>
/// <param name="js">The tab's browser.</param>
/// <param name="catalog">The surfaces a tab can show.</param>
/// <param name="tabs">What every tab of the host shows, shared by their circuits; null in a host
/// where no page asks which are open.</param>
public sealed class BrowserTabShellWindows(IJSRuntime js, ISurfaceCatalog catalog, SingleSurfaceWindows? tabs = null) : IShellWindows
{
    private const string AppTitle = "Backlog";

    /// <summary>This tab among <c>tabs</c>: no head names it.</summary>
    private readonly string _tab = Guid.NewGuid().ToString("N");

    /// <summary>The surface this tab last reported; null before the first report and once the page
    /// went.</summary>
    private string? _shows;

    private bool _connectionLost;

    /// <inheritdoc />
    public void Open(string surfaceId, IReadOnlyDictionary<string, string>? query = null) => _ = OpenAsync(surfaceId, query);

    /// <inheritdoc />
    /// <remarks>False while prerendering, for a tab already gone, and for a pop-up the
    /// browser blocked. A surface with a single window has one tab, found by its name. A
    /// browser finds a name only among tabs opened from one another, so a tab opened by
    /// typing the address is not found and a second one opens.</remarks>
    public async Task<bool> OpenAsync(string surfaceId, IReadOnlyDictionary<string, string>? query = null)
    {
        var request = catalog.Read(surfaceId, query);
        var path = SurfaceWindowRoute.PathFor(request.SurfaceId, request.Query);
        return catalog.TryGet(request.SurfaceId, out var surface) && surface.Window.Single
            ? await AskAsync("backlogShellWindow.openNamed", path, TabName(surface.Id), request.Query.Count > 0).ConfigureAwait(false)
            : await AskAsync("backlogShellWindow.open", path).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>Finds the tab this opened before, by its name, and never one opened by
    /// <see cref="OpenAsync"/>, which names none. A tab that turns to the query is loaded again,
    /// also when it already shows it.</remarks>
    public Task<bool> FocusAnyOrOpenAsync(string surfaceId, IReadOnlyDictionary<string, string> query, bool show = false) =>
        AskAsync("backlogShellWindow.openNamed", SurfaceWindowRoute.PathFor(surfaceId, query), TabName(surfaceId), show);

    private static string TabName(string surfaceId) => $"backlog-{surfaceId}";

    private async Task<bool> AskAsync(string identifier, params object?[] arguments)
    {
        try
        {
            return await js.InvokeAsync<bool>(identifier, arguments).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    /// <remarks>A tab opened by typing the address counts too, though
    /// <see cref="OpenAsync"/> does not find that one.</remarks>
    public bool IsOpen(string surfaceId) => tabs?.KeyOf(surfaceId) is not null;

    /// <inheritdoc />
    public event Action? OpenChanged
    {
        add
        {
            if (tabs is not null) tabs.Changed += value;
        }

        remove
        {
            if (tabs is not null) tabs.Changed -= value;
        }
    }

    /// <inheritdoc />
    public void ReportShowing(string windowKey, string surfaceId, IReadOnlyDictionary<string, string> query)
    {
        _shows = surfaceId;
        if (!_connectionLost) tabs?.Showing(_tab, surfaceId);
    }

    /// <inheritdoc />
    public void ReportGone(string windowKey)
    {
        _shows = null;
        tabs?.Forget(_tab);
    }

    /// <summary>The tab's connection dropped, so the other tabs no longer count what it shows as
    /// open.</summary>
    /// <remarks>A browser that closes a busy tab sends no goodbye, and its circuit is kept for a
    /// while in case the tab comes back.</remarks>
    public void ConnectionLost()
    {
        _connectionLost = true;
        tabs?.Forget(_tab);
    }

    /// <summary>The tab's connection is up: after <see cref="ConnectionLost"/>, what the tab last
    /// reported counts as open again. Does nothing on a first connection.</summary>
    public void ConnectionBack()
    {
        if (!_connectionLost) return;

        _connectionLost = false;
        if (_shows is { } surfaceId) tabs?.Showing(_tab, surfaceId);
    }

    /// <summary>A tab's title: the surface's, then the app's — what
    /// <see cref="SetTitle"/> writes and a popped-out page's <c>PageTitle</c> says.</summary>
    public static string TabTitle(string surfaceTitle) => $"{surfaceTitle} - {AppTitle}";

    /// <inheritdoc />
    /// <remarks>A browser closes only a tab a script opened; any other stays open,
    /// and that is the browser's rule rather than this page's.</remarks>
    public void Close(string windowKey) => Run("backlogShellWindow.close");

    /// <inheritdoc />
    public void SetTitle(string windowKey, string title) => Run("backlogShellWindow.setTitle", TabTitle(title));

    /// <inheritdoc />
    /// <remarks>Nothing: a page in a browser cannot bring the desktop app's window
    /// to the front, as <see cref="IShellWindows.CanActivateMainWindow"/> says.</remarks>
    public void ActivateMainWindow()
    {
    }

    private void Run(string identifier, params object?[] arguments)
    {
        try
        {
            _ = Settle(js.InvokeVoidAsync(identifier, arguments));
        }
        catch (InvalidOperationException)
        {
            // Prerendering: there is no browser on the other end yet. The
            // interactive render that follows asks again.
        }
    }

    private static async Task Settle(ValueTask call)
    {
        try
        {
            await call.ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException or InvalidOperationException)
        {
            // The tab went, or the browser refused; nothing on the server to undo.
        }
    }
}
