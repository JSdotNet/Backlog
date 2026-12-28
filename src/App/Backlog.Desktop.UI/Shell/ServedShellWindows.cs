using Backlog.SharedKernel;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// <see cref="IShellWindows"/> for a page the desktop app serves: the head's windows while the page
/// is in one of them, and a browser tab's otherwise.
/// </summary>
/// <remarks>
/// Decision: local ADR 0098 §10. Never <see cref="IDisposable"/>, and never replaced by the head's
/// own instance: a page's container disposes what its factories return, and the head's windows
/// outlive every page.
/// </remarks>
/// <param name="tab">The page's own browser tab.</param>
/// <param name="head">The head's windows; null in a host that has none.</param>
/// <param name="current">Which of the head's windows the page is in, asked on every call: the page's
/// root names it after this is built.</param>
public sealed class ServedShellWindows(IShellWindows tab, IShellWindows? head, CurrentShellWindow current) : IShellWindows
{
    private IShellWindows Windows => current.Key is null ? tab : head ?? tab;

    /// <inheritdoc />
    /// <remarks>The head's answer always: the page asks it to learn whether it is in one.</remarks>
    public bool HasWindow(string windowKey) => head?.HasWindow(windowKey) == true;

    /// <inheritdoc />
    public void Open(string surfaceId, IReadOnlyDictionary<string, string>? query = null) => Windows.Open(surfaceId, query);

    /// <inheritdoc />
    public Task<bool> OpenAsync(string surfaceId, IReadOnlyDictionary<string, string>? query = null) => Windows.OpenAsync(surfaceId, query);

    /// <inheritdoc />
    public Task<bool> FocusOrOpenAsync(string surfaceId, IReadOnlyDictionary<string, string> query) => Windows.FocusOrOpenAsync(surfaceId, query);

    /// <inheritdoc />
    public Task<bool> FocusAnyOrOpenAsync(string surfaceId, IReadOnlyDictionary<string, string> query, bool show = false) =>
        Windows.FocusAnyOrOpenAsync(surfaceId, query, show);

    /// <inheritdoc />
    public void Close(string windowKey) => Windows.Close(windowKey);

    /// <inheritdoc />
    public void SetTitle(string windowKey, string title) => Windows.SetTitle(windowKey, title);

    /// <inheritdoc />
    public void ActivateMainWindow() => Windows.ActivateMainWindow();

    /// <inheritdoc />
    public bool CanActivateMainWindow => Windows.CanActivateMainWindow;

    /// <inheritdoc />
    public bool CanKeepOnTop => Windows.CanKeepOnTop;

    /// <inheritdoc />
    public bool IsOnTop(string windowKey) => Windows.IsOnTop(windowKey);

    /// <inheritdoc />
    public void SetOnTop(string windowKey, bool onTop) => Windows.SetOnTop(windowKey, onTop);

    /// <inheritdoc />
    public bool CanRemember => Windows.CanRemember;

    /// <inheritdoc />
    public bool IsRemembered(string windowKey) => Windows.IsRemembered(windowKey);

    /// <inheritdoc />
    public void SetRemembered(string windowKey, bool remembered) => Windows.SetRemembered(windowKey, remembered);

    /// <inheritdoc />
    public void ReportShowing(string windowKey, string surfaceId, IReadOnlyDictionary<string, string> query) =>
        Windows.ReportShowing(windowKey, surfaceId, query);

    /// <inheritdoc />
    public void ReportGone(string windowKey) => Windows.ReportGone(windowKey);

    /// <inheritdoc />
    public bool IsOpen(string surfaceId) => Windows.IsOpen(surfaceId);

    /// <inheritdoc />
    public event Action? OpenChanged
    {
        add => Windows.OpenChanged += value;
        remove => Windows.OpenChanged -= value;
    }

    /// <inheritdoc />
    public IDisposable? Attach(string windowKey, Func<SurfaceRequest, Task> show) => Windows.Attach(windowKey, show);
}
