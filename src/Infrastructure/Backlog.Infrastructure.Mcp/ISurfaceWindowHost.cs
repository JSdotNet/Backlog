namespace Backlog.Infrastructure.Mcp;

/// <summary>
/// What the host that serves <c>open_window</c> can do with a surface (local ADR 0098
/// §7): open it in a native window, and hand out a web link to it. A port because both
/// live in the desktop head under <c>src/App</c>, which this project may not reference;
/// the tool has already checked the surface and query against the catalog.
/// </summary>
public interface ISurfaceWindowHost
{
    /// <summary>
    /// Opens one more native window on <paramref name="surfaceId"/> with
    /// <paramref name="query"/>, beside the main window — or, for a surface with a single
    /// window, brings the open one forward — and answers once it is known whether one is
    /// open: false when this host has no native windows to open — the web
    /// harness — or the window could not be built, and nothing was opened.
    /// </summary>
    Task<bool> TryOpenWindowAsync(string surfaceId, IReadOnlyDictionary<string, string> query);

    /// <summary>
    /// The full web address of the surface's page with <paramref name="query"/>, a link
    /// token of its own appended where this host guards its pages with one. Null when
    /// nothing serves the pages now, and no token was minted. A host that mints a token
    /// logs the link, never the token (local ADR 0093 §11).
    /// </summary>
    /// <param name="surfaceId">The surface the link opens.</param>
    /// <param name="query">The query the link carries.</param>
    /// <param name="caller">Who asked for the link: the MCP client, as it named itself.</param>
    Uri? WebLink(string surfaceId, IReadOnlyDictionary<string, string> query, string caller);
}
