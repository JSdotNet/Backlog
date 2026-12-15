using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The remarks each row of a Devbook menu is marked with, tallied once per menu load or
/// store change and kept as a lookup, so a render of the menu never reads the store.
/// <para>
/// A row is asked about by the chapter key the read view keeps its remarks under
/// (<see cref="ChapterKey"/>), with the branch the repository is read from, so a row is
/// marked exactly when opening it shows those remarks. A folder rolls up every page
/// beneath it, its own page included, counting a file several rows open once.
/// </para>
/// </summary>
public sealed class DevbookMenuRemarks
{
    private static readonly Dictionary<string, string> SectionFolders =
        DevbookFolderSetting.Defaults()
            .ToDictionary(folder => DevbookTabKeys.AreaKey(folder.Key), folder => folder.LegacyRelativePath, StringComparer.Ordinal);

    private readonly Dictionary<RowKey, DevbookRemarkTally> _rows;

    private DevbookMenuRemarks(Dictionary<RowKey, DevbookRemarkTally> rows) => _rows = rows;

    /// <summary>Nothing marked: a Brain, or a pane with no store.</summary>
    public static DevbookMenuRemarks None { get; } = new([]);

    /// <summary>What <paramref name="node"/> is marked with; none for a row the tally
    /// never met or that has no remarks.</summary>
    public DevbookRemarkTally For(DevbookMenuNode node) =>
        _rows.TryGetValue(RowKey.Of(node), out var tally) ? tally : DevbookRemarkTally.None;

    /// <summary>
    /// The key the read view keeps <paramref name="node"/>'s remarks under, or null for a
    /// row that is no page: a message, a folder whose row opens no file of its own, and
    /// every row of the Brain, which the menu does not mark.
    /// <list type="bullet">
    /// <item>A section row: the area's conventional folder in front of its path
    /// (<c>.domain/orders/context.md</c>) — the store folds a relocated folder's spelling
    /// to it.</item>
    /// <item>A review-folder row: the review folder in front of its path, as
    /// <c>ReviewFolderDevbookPanel</c> keys it (local ADR 0077 §3).</item>
    /// <item>An instructions row: its path, already repository-relative.</item>
    /// </list>
    /// A domain unit row's anchor is dropped: the remarks are the file's.
    /// </summary>
    public static string? ChapterKey(DevbookMenuNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        if (node.Kind == DevbookMenuNodeKind.Message || DevbookTabKeys.IsPersonalTabKey(node.AreaKey)) return null;

        var path = DevbookChapterKey.Normalize(node.Path);
        if (path.Length == 0) return null;
        if (node.Kind == DevbookMenuNodeKind.Folder && !path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;

        if (DevbookTabKeys.TryReviewFolder(node.AreaKey, out var reviewFolder))
        {
            return $"{reviewFolder.Trim().Replace('\\', '/').Trim('/')}/{path}";
        }

        return SectionFolders.TryGetValue(node.AreaKey, out var folder) && folder.Length > 0
            ? $"{folder}/{path}"
            : path;
    }

    /// <summary>The marks of every row of <paramref name="tree"/>, each page asked of
    /// <paramref name="store"/> once, under <paramref name="repositoryAlias"/> and
    /// <paramref name="branch"/>.</summary>
    public static DevbookMenuRemarks Tally(DevbookMenuTree tree, IDevbookAnnotationStore store, string? repositoryAlias, string? branch)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(store);

        var pages = new Dictionary<string, DevbookRemarkTally>(StringComparer.OrdinalIgnoreCase);
        var rows = new Dictionary<RowKey, DevbookRemarkTally>();

        foreach (var root in tree.Roots) Walk(root);

        return rows.Count == 0 ? None : new DevbookMenuRemarks(rows);

        // The pages with remarks at or beneath a row, by key, so a file two rows open
        // is one page to the folder above them.
        HashSet<string> Walk(DevbookMenuNode node)
        {
            var marked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (ChapterKey(node) is { } key)
            {
                if (!pages.TryGetValue(key, out var own))
                {
                    own = DevbookRemarkTally.Of(store.List(repositoryAlias, key, branch));
                    pages[key] = own;
                }

                if (!own.IsNone) marked.Add(key);
            }

            foreach (var child in node.Children) marked.UnionWith(Walk(child));

            if (marked.Count > 0)
            {
                var tally = DevbookRemarkTally.None;
                foreach (var page in marked) tally += pages[page];
                rows[RowKey.Of(node)] = tally;
            }

            return marked;
        }
    }

    /// <summary>The remarks on each of <paramref name="paths"/> — chapter keys as the read
    /// view keeps them — that has any, each asked of <paramref name="store"/> once. The
    /// architecture surface's navigation marks its chapter and record lines from it.</summary>
    public static IReadOnlyDictionary<string, DevbookRemarkTally> ForPaths(
        IEnumerable<string> paths,
        IDevbookAnnotationStore store,
        string? repositoryAlias,
        string? branch)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(store);

        var tallies = new Dictionary<string, DevbookRemarkTally>(StringComparer.OrdinalIgnoreCase);
        var asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !asked.Add(path)) continue;

            var tally = DevbookRemarkTally.Of(store.List(repositoryAlias, path, branch));
            if (!tally.IsNone) tallies[path] = tally;
        }

        return tallies;
    }

    /// <summary>A row by value rather than by reference: the pane hands the tree back
    /// rows copied with <c>with</c> — the area overview row — and the same row read
    /// twice is the same row.</summary>
    private readonly record struct RowKey(string AreaKey, string Key, string Path, DevbookMenuNodeKind Kind)
    {
        public static RowKey Of(DevbookMenuNode node) => new(node.AreaKey, node.Key, node.Path, node.Kind);
    }
}
