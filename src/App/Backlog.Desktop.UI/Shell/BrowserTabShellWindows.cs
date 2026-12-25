using Backlog.SharedKernel;
using Microsoft.JSInterop;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// <see cref="IShellWindows"/> for a surface served as a web page: a pop-out opens
/// <c>/window/{surfaceId}</c> in a new tab, and a window's title and close are its tab's.
/// The window keys passed in are ignored: a circuit is one tab. A tab is never reopened at
/// start nor kept on top. Scoped, one per circuit, for its <see cref="IJSRuntime"/>; every
/// call but <see cref="OpenAsync"/> is fire and forget, as a prerendering page or a closed
/// tab has no browser to speak to.
/// </summary>
/// <remarks>Decision: local ADR 0098 §10</remarks>
public sealed class BrowserTabShellWindows(IJSRuntime js, ISurfaceCatalog catalog) : IShellWindows
{
    private const string AppTitle = "Backlog";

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
        try
        {
            return catalog.TryGet(request.SurfaceId, out var surface) && surface.Window.Single
                ? await js.InvokeAsync<bool>("backlogShellWindow.openNamed", path, $"backlog-{surface.Id}", request.Query.Count > 0).ConfigureAwait(false)
                : await js.InvokeAsync<bool>("backlogShellWindow.open", path).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException or InvalidOperationException)
        {
            return false;
        }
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
    /// to the front. Show in main window has already switched it.</remarks>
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
