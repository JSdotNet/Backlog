namespace Backlog.SharedKernel;

/// <summary>
/// A screen of the desktop shell that a module brings rather than the shell
/// (local ADR 0098 §2), held by <see cref="ISurfaceCatalog"/>.
/// <para>
/// The component must declare both <see cref="QueryParameter"/>
/// (<c>IReadOnlyDictionary&lt;string, string&gt;</c>) and <see cref="CloseParameter"/>
/// (<c>EventCallback</c>): <c>DynamicComponent</c> refuses an undeclared parameter. The
/// close callback has no delegate in a window of its own, where the OS closes it.
/// </para>
/// </summary>
/// <param name="Id">The surface's stable, lower-case id, such as <c>devbook</c>: what
/// a route, a tool and a link name. Unique in the catalog, which refuses a second
/// registration of one.</param>
/// <param name="Title">The surface's name in the header and in its window's title.</param>
/// <param name="Group">Whether the surface is a main view or a takeover.</param>
/// <param name="Order">Its place within its <paramref name="Group"/> in the header,
/// lowest first.</param>
/// <param name="Component">The Razor component that renders it.</param>
/// <param name="FeatureKey">The feature the surface is offered behind, or null for
/// one that is always offered. While it is off the catalog leaves the surface out
/// everywhere it is read, or offers <see cref="WhileOff"/> in its place.</param>
/// <param name="QueryKeys">The query keys the surface accepts, such as
/// <c>chapter</c> and <c>scope</c> (local ADR 0098 §9), or null for none.</param>
/// <param name="EscapeCloses">Whether Escape closes the surface, as it closes a
/// takeover, and whether the shell moves focus onto it when it opens. False for a
/// surface that keeps Escape for keys of its own — the Inbox, which leaves triage
/// with it — and takes focus inside itself. A view is never closed, whatever this
/// says.</param>
public sealed record ShellSurface(
    string Id,
    string Title,
    ShellSurfaceGroup Group,
    int Order,
    Type Component,
    string? FeatureKey = null,
    IReadOnlyList<string>? QueryKeys = null,
    bool EscapeCloses = true)
{
    /// <summary>The id reserved for the Review pane of the management bots'
    /// proposal queue (local ADR 0098 §2). Until that pane registers its surface the
    /// catalog answers it as not available, the same as an unknown id.</summary>
    public const string ProposalsId = "proposals";

    /// <summary>What the surface's own window offers.</summary>
    public ShellSurfaceWindow Window { get; init; } = new();

    /// <summary>What the catalog offers under this id while the surface's feature is off;
    /// null for nothing. It has the same id.</summary>
    public ShellSurface? WhileOff { get; init; }

    /// <summary>The name of the component parameter the query is handed in.</summary>
    public const string QueryParameter = "Query";

    /// <summary>The name of the component parameter the close callback is handed in.</summary>
    public const string CloseParameter = "OnClose";
}

/// <summary>How a surface behaves in a window of its own.</summary>
/// <remarks>Decision: local ADR 0098 §6</remarks>
/// <param name="Single">Whether at most one window shows the surface: opening it again
/// brings that window forward.</param>
/// <param name="RepositoryChips">Whether the window's header draws the repository scope
/// chips, the Brain's among them.</param>
/// <param name="ShowInMainWindow">Whether the main window can show the surface at all; only
/// then does the window's header offer Show in main window.</param>
/// <param name="OneRepository">Whether the window shows one repository of its own: the one its
/// <c>scope</c> names, asked for while it names none, picked on chips that leave the Brain
/// out. Such a window reads no task.</param>
/// <param name="Served">Whether the desktop app's window loads the page its loopback listener serves,
/// so the surface renders off the window's own thread. See local ADR 0098 §10.</param>
/// <param name="OwnScope">Whether the window keeps repository chips of its own: they take several
/// with Ctrl, and a remembered window reopens on them. Such a surface registers no <c>scope</c>
/// query key: it reads the scope from the window's state.</param>
public sealed record ShellSurfaceWindow(
    bool Single = false,
    bool RepositoryChips = true,
    bool ShowInMainWindow = true,
    bool OneRepository = false,
    bool Served = false,
    bool OwnScope = false);

/// <summary>
/// The two kinds of surface the shell header lists (local ADR 0098 §2), in the
/// order the catalog lists them.
/// </summary>
public enum ShellSurfaceGroup
{
    /// <summary>A main view the view switch picks — Tasks, Roadmap, Board,
    /// Goals. Exactly one is on screen while no takeover is.</summary>
    View,

    /// <summary>A surface that takes the whole window in place of the main view,
    /// which waits underneath.</summary>
    Takeover,
}
