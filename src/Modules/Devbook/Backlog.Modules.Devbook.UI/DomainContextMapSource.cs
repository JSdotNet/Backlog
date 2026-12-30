using Backlog.SharedKernel.C4;
using Backlog.UI.Components.Diagrams;

namespace Backlog.Modules.Devbook.UI;

/// <summary>
/// Where the Domain view reads its context map from. Since devbook contract 39 the C4
/// workspace holds the contexts: each <c>context.md</c> names its element in <c>c4</c>,
/// the element's tag is its subdomain class, and the workspace's relationships are the
/// lines. Until a repository has migrated, no <c>context.md</c> names one and
/// <c>context-map.md</c> is read instead — so the view stands on either side of the
/// migration, and while it runs with the app open. Once <c>context-map.md</c> is gone,
/// the published languages and the strategic rules are read from the chapter the
/// migration moved them to, <c>architecture/08-crosscutting-concepts.md</c>.
/// </summary>
internal static class DomainContextMapSource
{
    /// <summary>The map: the workspace's when any context names an element in it,
    /// else <c>context-map.md</c>'s, else <see langword="null"/> with nothing to read.</summary>
    /// <param name="catalog">The architecture folder's C4 catalog, or
    /// <see langword="null"/> where the host composes none.</param>
    public static ContextMap? Read(DomainDevbookView view, C4Catalog? catalog, IReadOnlyList<ContextMapSource> sources)
    {
        var markdown = ContextMapMarkdown(view);
        if (Workspace(catalog) is { } workspace && Elements(catalog!) is { Count: > 0 } elements)
        {
            return ContextMaps.FromWorkspace(workspace, elements, sources, markdown, markdown is null ? Concepts(view)?.Text : null);
        }
        return markdown is null ? null : ContextMaps.Read(markdown, sources);
    }

    /// <summary>The architecture folder's cross-cutting concepts chapter beside the
    /// domain folder — where migration 039 moved the published languages and the
    /// strategic rules — as the path a relative link in it resolves against and its
    /// text; <see langword="null"/> when there is none.</summary>
    public static (string Path, string Text)? Concepts(DomainDevbookView view) =>
        DomainDevbookStore.ReadArchitectureChapter(view, "08-crosscutting-concepts.md");

    /// <summary>The C4 catalog for <paramref name="alias"/>, or <see langword="null"/>
    /// where the host composes no C4 store or the architecture folder cannot be read:
    /// the map then falls back to <c>context-map.md</c> rather than failing.</summary>
    public static async Task<C4Catalog?> CatalogAsync(C4DevbookStore? store, string? alias)
    {
        if (store is null) return null;
        try
        {
            return await store.LoadAsync(alias).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The architecture folder is the map's first source, not its only one:
            // whatever stops it reading, the page falls back to context-map.md.
            return null;
        }
    }

    /// <summary>The <c>context-map.md</c> beside the contexts, or <see langword="null"/>
    /// once it is gone.</summary>
    public static string? ContextMapMarkdown(DomainDevbookView view)
    {
        var path = view.ContextMap.Path;
        return string.IsNullOrEmpty(path) ? null : DomainDevbookStore.ReadText(view, path);
    }

    /// <summary>The authored <c>workspace.dsl</c>; never the model derived from the
    /// chapters' fences, which no <c>c4</c> field names.</summary>
    private static C4Workspace? Workspace(C4Catalog? catalog) =>
        catalog is { Available: true } ? catalog.Workspaces.FirstOrDefault(entry => !entry.Derived)?.Workspace : null;

    /// <summary>Each context folder's element: the <c>c4</c> on its <c>context.md</c>'s
    /// file-level block, as the catalog resolved it.</summary>
    internal static IReadOnlyList<ContextMapElement> Elements(C4Catalog catalog) =>
    [
        .. catalog.Links
            .Where(link => link.Kind == C4LinkKind.About && link.Record.Kind == C4RecordKind.Domain && link.Section is null)
            .Select(link => (Slug: ContextSlug(link.Record.Path), link.ElementId))
            .Where(pair => pair.Slug is not null)
            .Select(pair => new ContextMapElement(pair.Slug!, pair.ElementId))
            .DistinctBy(element => element.Slug, StringComparer.OrdinalIgnoreCase)
    ];

    /// <summary>The folder of a <c>&lt;slug&gt;/context.md</c> path, or null for any other file.</summary>
    private static string? ContextSlug(string path)
    {
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && string.Equals(parts[^1], "context.md", StringComparison.OrdinalIgnoreCase) ? parts[^2] : null;
    }
}
