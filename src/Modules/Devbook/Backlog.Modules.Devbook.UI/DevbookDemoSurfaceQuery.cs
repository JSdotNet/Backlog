namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The query keys the demo window's surface accepts (local ADR 0098 §9): which
/// repository, which Domain page, which of its demos, and the place to open at.
/// </summary>
public static class DevbookDemoSurfaceQuery
{
    /// <summary>The demo window's id in the surface catalog.</summary>
    public const string SurfaceId = "devbook-demo";

    /// <summary>The repository the page is in, written as
    /// <see cref="DevbookSurfaceQuery.ScopeFor"/> writes a scope. Deliberately not
    /// <c>scope</c>: a window's scope chips rewrite a surface's <c>scope</c> query
    /// (<c>.devbook/design/interaction-guidelines.md#shell-header</c>), and a demo belongs to its page, not to the window's scope.</summary>
    public const string Repository = "repo";

    /// <summary>The Domain menu path whose demos are read: a context folder, a page's
    /// file, or a Behaviour row.</summary>
    public const string Page = "page";

    /// <summary>The demo's repository path, as the page lists it. The window shows it
    /// only when it is one of the page's demos.</summary>
    public const string Demo = "demo";

    /// <summary>The demo address to open first; without it, the first the page names.</summary>
    public const string Place = "place";

    /// <summary>Every key, in the order the surface registers them.</summary>
    public static IReadOnlyList<string> Keys { get; } = [Repository, Page, Demo, Place];

    /// <summary>The query that opens <paramref name="demoPath"/> of <paramref name="page"/>
    /// in <paramref name="repositoryAlias"/>, with <see cref="Place"/> only when there is one.</summary>
    public static Dictionary<string, string> For(string repositoryAlias, string page, string demoPath, string? place)
    {
        var query = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Repository] = DevbookSurfaceQuery.ScopeFor(repositoryAlias),
            [Page] = page,
            [Demo] = demoPath,
        };
        if (!string.IsNullOrEmpty(place)) query[Place] = place;
        return query;
    }
}
