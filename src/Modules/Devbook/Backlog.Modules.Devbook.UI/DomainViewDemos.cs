using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The click demos a Domain view page owns (local ADR 0047), each a Demo reading
/// in the page's Reading group beside Unit view and As written.
/// Which demos a page owns, and what each holds, is DevbookDemos' answer — the one
/// the old panel draws: the demo beside the file by name, and every demo its own
/// or its chapters' <c>demo</c> field names, once each, with those places as the
/// frame's chips. A folder row is the context, so its demo is context.md's
/// demo.html. The context map owns none.
/// </summary>
internal static class DomainViewDemos
{
    /// <summary>The demos the page a menu path opens owns, read off disk: none for
    /// Context map, Behaviour, no row, or a page the store cannot read — the page says why.</summary>
    internal static async Task<IReadOnlyList<DevbookDemos.LoadedDemo>> ReadAsync(
        DomainDevbookStore? store, string? alias, string? selectedPath, IServiceProvider services, Func<bool> stale)
    {
        if (store is null || DomainViewUnit.PageFor(selectedPath) is DomainViewPage.None or DomainViewPage.ContextMap or DomainViewPage.Behaviour) return [];

        try
        {
            var view = await store.LoadAsync(alias);
            if (stale()) return [];

            // On the pool: a context's documents are read on first access, and the
            // desktop host's dispatcher is the UI thread.
            return await Task.Run(() => Page(view, selectedPath)) is { } document
                ? await DevbookDemos.ReadAsync(document, view.RootPath, services)
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The document a menu path opens, found as the pages find it: a
    /// context's folder is its <c>context.md</c>.</summary>
    internal static DomainDevbookDocument? Page(DomainDevbookView view, string? selectedPath)
    {
        if (view.Error is not null) return null;

        var relative = (selectedPath ?? string.Empty).Replace('\\', '/').Trim('/');
        if (relative.Length == 0) return null;
        if (!relative.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) relative += "/" + DevbookReadingConvention.ContextDemoPage;

        var slug = relative.Split('/')[0];
        var context = view.Contexts.FirstOrDefault(c => string.Equals(c.Slug, slug, StringComparison.OrdinalIgnoreCase));
        return context?.Documents.FirstOrDefault(d => string.Equals(d.Path, ".domain/" + relative, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>"Demo" for a page's one demo; with several, each says which it is
    /// by its file's stem — <c>features</c> for <c>features.demo.html</c>.</summary>
    internal static string Label(DevbookDemos.LoadedDemo demo, int count) =>
        count == 1 ? "Demo" : $"Demo · {Stem(demo.Path)}";

    internal static string Stem(string path)
    {
        var name = path.Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..];
        if (string.Equals(name, DevbookReadingConvention.ContextDemo, StringComparison.OrdinalIgnoreCase)) return Path.GetFileNameWithoutExtension(name);
        return name.EndsWith(DevbookReadingConvention.DemoSuffix, StringComparison.OrdinalIgnoreCase)
            ? name[..^DevbookReadingConvention.DemoSuffix.Length]
            : Path.GetFileNameWithoutExtension(name);
    }
}
