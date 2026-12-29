using Backlog.SharedKernel;
using Microsoft.AspNetCore.Components;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// Opens a registered surface in an OS window of its own, beside the main window
/// (local ADR 0098 §6). The desktop head answers it with <c>ShellWindows</c>, a
/// window per call; a host with no windows to open composes none, and a caller
/// resolves it as optional.
/// </summary>
public interface IShellWindows
{
    /// <summary>Opens another window on <paramref name="surfaceId"/>, with the query
    /// keys that surface registered. Every call opens one more, except for a surface with a
    /// single window (<see cref="ShellSurfaceWindow.Single"/>): an open one is brought
    /// forward, and shows <paramref name="query"/> when that holds anything.</summary>
    void Open(string surfaceId, IReadOnlyDictionary<string, string>? query = null);

    /// <summary>Opens another window on <paramref name="surfaceId"/>, as
    /// <see cref="Open"/> does, and answers once it is known whether the window was
    /// built and handed to the system: false when there was nothing to open it in, or
    /// building it failed. What a caller that reports the outcome — the
    /// <c>open_window</c> tool — awaits, so it never says "opened" before a window
    /// exists.</summary>
    Task<bool> OpenAsync(string surfaceId, IReadOnlyDictionary<string, string>? query = null);

    /// <summary>Brings forward the popped-out window that shows <paramref name="surfaceId"/>
    /// with exactly <paramref name="query"/>, or opens one when none does, and answers whether
    /// one is on screen: what the request window of local ADR 0093 §12 needs, where opening it
    /// again focuses the open one. A surface with a single window is found by its id alone, as
    /// <see cref="Open"/> finds it. A host that cannot tell its windows apart opens another.</summary>
    Task<bool> FocusOrOpenAsync(string surfaceId, IReadOnlyDictionary<string, string> query) => OpenAsync(surfaceId, query);

    /// <summary>Brings forward a popped-out window that shows <paramref name="surfaceId"/>,
    /// whatever it shows of it, or opens one on <paramref name="query"/> when none does, and
    /// answers whether one is on screen.</summary>
    /// <param name="surfaceId">The surface to bring forward.</param>
    /// <param name="query">What a window opened for this shows.</param>
    /// <param name="show">Whether a window brought forward turns to <paramref name="query"/> too;
    /// without it, that window keeps what it shows.</param>
    Task<bool> FocusAnyOrOpenAsync(string surfaceId, IReadOnlyDictionary<string, string> query, bool show = false) => OpenAsync(surfaceId, query);

    /// <summary>Whether <paramref name="windowKey"/> names a popped-out window that is open here.
    /// False from a host that names none.</summary>
    bool HasWindow(string windowKey) => false;

    /// <summary>Closes the popped-out window <paramref name="windowKey"/> names. The
    /// main window is never closed this way.</summary>
    void Close(string windowKey);

    /// <summary>Writes <paramref name="title"/> into the popped-out window's title
    /// bar, after a jump switched the surface it shows.</summary>
    void SetTitle(string windowKey, string title);

    /// <summary>Brings the main window to the front, out of the notification area too.</summary>
    void ActivateMainWindow();

    /// <summary>Whether <see cref="ActivateMainWindow"/> does anything here. A browser tab
    /// cannot bring another forward, so its page tells the reader to switch.</summary>
    bool CanActivateMainWindow => false;

    /// <summary>Whether a popped-out window can be kept on top of other windows here.
    /// Only a head with OS windows can: a browser tab cannot, so a host that cannot
    /// says no and its windows show no pin.</summary>
    bool CanKeepOnTop => false;

    /// <summary>Whether the popped-out window <paramref name="windowKey"/> names is kept
    /// on top of other windows.</summary>
    bool IsOnTop(string windowKey) => false;

    /// <summary>Keeps the popped-out window <paramref name="windowKey"/> names on top of
    /// other windows, or lets it go, and remembers that for its surface's next window.
    /// One value per surface, so with two windows of a surface open the last press
    /// wins. Does nothing where <see cref="CanKeepOnTop"/> is false.</summary>
    void SetOnTop(string windowKey, bool onTop)
    {
    }

    /// <summary>Whether a popped-out window can be remembered to reopen on the next
    /// start (local ADR 0098 §7): true in the desktop head only. A host that answers
    /// false — a browser tab, a test — draws no Remember toggle.</summary>
    bool CanRemember => false;

    /// <summary>Whether the popped-out window <paramref name="windowKey"/> names is
    /// remembered to reopen on the next start.</summary>
    bool IsRemembered(string windowKey) => false;

    /// <summary>Marks the popped-out window <paramref name="windowKey"/> names
    /// remembered, so it reopens on the next start on what it shows then, or forgets
    /// it. Changes that one window alone.</summary>
    void SetRemembered(string windowKey, bool remembered)
    {
    }

    /// <summary>What the popped-out window <paramref name="windowKey"/> names shows
    /// now, after a jump or a scope change: what a remembered window reopens on. An empty key
    /// is a window no head names, such as a browser's tab.</summary>
    void ReportShowing(string windowKey, string surfaceId, IReadOnlyDictionary<string, string> query)
    {
    }

    /// <summary>The page in the window <paramref name="windowKey"/> names, empty as for
    /// <see cref="ReportShowing"/>, stopped showing. Only a host that cannot see its windows
    /// close needs it.</summary>
    void ReportGone(string windowKey)
    {
    }

    /// <summary>Whether a popped-out window shows <paramref name="surfaceId"/>, so asking for a
    /// surface with a single window brings that one forward. False from a host that cannot
    /// tell.</summary>
    bool IsOpen(string surfaceId) => false;

    /// <summary>Raised when <see cref="IsOpen"/> may answer differently, on whatever thread
    /// changed it.</summary>
    event Action? OpenChanged
    {
        add { }
        remove { }
    }

    /// <summary>The page in the window <paramref name="windowKey"/> names offers to show what
    /// its head is asked for while the window is open. The returned handle withdraws the
    /// offer; null from a host that never asks a page.</summary>
    /// <param name="windowKey">The window the page is in.</param>
    /// <param name="show">Shows a request in the page. Invoked off the page's
    /// synchronisation context, so it marshals onto its own.</param>
    IDisposable? Attach(string windowKey, Func<SurfaceRequest, Task> show) => null;
}

/// <summary>
/// The route a popped-out window renders (local ADR 0098 §9), and the name of the
/// value that tells one window from another.
/// </summary>
public static class SurfaceWindowRoute
{
    /// <summary>The route's template; <see cref="SurfaceWindow"/> is its page.</summary>
    public const string Template = "/window/{SurfaceId}";

    /// <summary>The key of an address that names the repository scope its window opens on
    /// (local ADR 0098 §9): a repository, or <see cref="BrainScopeValue"/>. A window that keeps a
    /// scope of its own (<see cref="ShellSurfaceWindow.OwnScope"/>) reads several, as
    /// <see cref="ScopeOf"/> writes them.</summary>
    public const string ScopeKey = "scope";

    /// <summary>The <see cref="ScopeKey"/> value that names the Brain.</summary>
    public const string BrainScopeValue = "brain";

    /// <summary>How <see cref="ScopeOf"/> writes a repository whose alias is
    /// <see cref="BrainScopeValue"/>: unescaped it is that alias, and as written it is not the
    /// Brain.</summary>
    private const string RepositoryNamedBrain = "%62rain";

    /// <summary>The <see cref="ScopeKey"/> value for <paramref name="members"/> of a scope, the
    /// anchor first: each escaped, because an alias may hold a comma, and joined by commas. Empty
    /// for no member, which is every repository; no value at all is a window asked for none.</summary>
    public static string ScopeOf(IEnumerable<string> members) =>
        string.Join(',', members.Select(member =>
            BrainScope.Is(member) ? BrainScopeValue
            : member == BrainScopeValue ? RepositoryNamedBrain
            : Uri.EscapeDataString(member)));

    /// <summary>The members of a scope that <see cref="ScopeOf"/> wrote as
    /// <paramref name="scope"/>.</summary>
    public static IReadOnlyList<string> ScopeMembers(string scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return
        [
            .. scope.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(member => member == BrainScopeValue ? BrainScope.Value : Uri.UnescapeDataString(member)),
        ];
    }

    /// <summary>The name the window's key is cascaded under, from the root
    /// component the window's head hands it to (<see cref="Routes.WindowKey"/>).</summary>
    public const string WindowKeyCascade = "ShellWindowKey";

    /// <summary>The path a window opens on: <c>/window/{surfaceId}</c> and the query,
    /// each key and value escaped. <see cref="SurfaceLink.Path"/> spells it, so the
    /// <c>open_window</c> tool's links name the same path.</summary>
    public static string PathFor(string surfaceId, IReadOnlyDictionary<string, string>? query = null) =>
        SurfaceLink.Path(surfaceId, query);

    /// <summary>The query of <paramref name="uri"/>, each key and value unescaped. A
    /// key given twice keeps its first value. <see cref="SurfaceLink.QueryOf"/> reads
    /// it, as it reads a <c>backlog://window/…</c> link's.</summary>
    public static Dictionary<string, string> QueryOf(string uri) => SurfaceLink.QueryOf(uri);

    /// <summary>Whether <paramref name="navigation"/> stands on this route — a popped-out
    /// window's page, whether or not its head named the window by a key: the harness and
    /// the desktop app's served pages render it with none.</summary>
    public static bool IsCurrent(NavigationManager navigation)
    {
        ArgumentNullException.ThrowIfNull(navigation);
        return navigation.ToBaseRelativePath(navigation.Uri).StartsWith("window/", StringComparison.OrdinalIgnoreCase);
    }
}
