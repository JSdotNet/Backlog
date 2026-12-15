using Backlog.Modules.Devbook.Adapters.FileSystem.Chapters;
using Backlog.Infrastructure.GitHub;

using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.Devbook;

public sealed partial class DevbookMenu(IDevbookFolderSource source)
{
    /// <summary>The path of the Domain area's Context map row. The row is
    /// synthesised: after devbook contract 39 it stands for the map drawn from the
    /// C4 workspace, with no file behind it; before it, a legacy
    /// <c>context-map.md</c> still sits there. The menu builds and sorts the row on
    /// this path, and the pane opens Domain on it.</summary>
    public const string ContextMapRowPath = "context-map.md";

    /// <summary>Re-published from the folder source so an open pane can rebuild
    /// its menu when the configured folder moves. The four knowledge stores
    /// forward it the same way; this is the one the pane subscribes to, and the
    /// only one, because a second forwarder on <see cref="DevbookScope"/> would
    /// only reload the same menu twice for one folder change — everything the
    /// scope answers is re-read on the render the reload brings with it.</summary>
    public event Action? Changed
    {
        add => source.Changed += value;
        remove => source.Changed -= value;
    }

    /// <summary>
    /// The rail, area by area.
    /// <para>
    /// Each area is <em>listed</em>, never fetched: the source is asked to make
    /// the folder listable — which for a branch is its index and nothing more —
    /// and the walk goes through the tree that source hands back rather than
    /// the disk, so a branch draws its menu before one of its chapters is here.
    /// The chapters arrive when a panel opens the area.
    /// </para>
    /// </summary>
    public async Task<DevbookMenuTree> LoadAsync(
        IReadOnlyCollection<string> visibleAreaKeys,
        string? repositoryAlias = null,
        CancellationToken cancellationToken = default,
        bool behaviourView = false)
    {
        ArgumentNullException.ThrowIfNull(visibleAreaKeys);
        cancellationToken.ThrowIfCancellationRequested();

        var folders = new List<DevbookMenuNode>();

        foreach (var folder in DevbookFolderSetting.Defaults()
                     .Where(folder => visibleAreaKeys.Contains(AreaKey(folder.Key), StringComparer.Ordinal)))
        {
            folders.Add(await ReadFolderAsync(folder, repositoryAlias, behaviourView, cancellationToken).ConfigureAwait(false));
        }

        // The review folders after the sections, in the order the keys list them.
        foreach (var key in visibleAreaKeys)
        {
            if (!DevbookTabKeys.TryReviewFolder(key, out var path)) continue;

            folders.Add(await ReadReviewFolderAsync(key, path, repositoryAlias, cancellationToken).ConfigureAwait(false));
        }

        return new DevbookMenuTree(folders);
    }

    /// <summary>
    /// One review folder's tab (local ADR 0077 §2): the folder listed as it is, its
    /// subfolders and Markdown files, with none of an area's conventions — no
    /// outline, no generated titles, no domain units or instruction roots. Listed
    /// through the folder source by the tab's own key, so it is read from the clone
    /// or from the devbook branch's snapshot exactly as a section is. Every row's
    /// path is relative to the review folder.
    /// </summary>
    private async Task<DevbookMenuNode> ReadReviewFolderAsync(string tabKey, string path, string? repositoryAlias, CancellationToken cancellationToken)
    {
        var location = await source.PrepareListingAsync(tabKey, repositoryAlias, cancellationToken).ConfigureAwait(false);

        if (!location.Available || location.FullPath is null)
        {
            return new DevbookMenuNode(tabKey, path, path, DevbookMenuNodeKind.Folder, tabKey, [], false, location.Message);
        }

        var tree = source.FileTree(location);
        var fullPath = location.FullPath;

        return await Task.Run(() =>
        {
            var children = EnumerateChildren(tree, fullPath, fullPath, tabKey, DevbookMenuOutline.None, cancellationToken, skipDotEntries: true);
            return new DevbookMenuNode(tabKey, path, path, DevbookMenuNodeKind.Folder, tabKey, children, true);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>What every personal tab key starts with, so a tab of the Brain
    /// never shares a key with a repository folder of the same name
    /// (<c>domain</c>, <c>design</c>, <c>ai</c>) and none of the pane's
    /// repository special cases reaches it. The value is stored in the pane's
    /// navigation state and stays <c>brain/</c>.</summary>
    public const string PersonalTabPrefix = DevbookTabKeys.PersonalTabPrefix;

    /// <summary>The key of the personal tab over <paramref name="folder"/>:
    /// <c>brain/work</c> for <c>work</c>.</summary>
    public static string PersonalTabKey(string folder)
    {
        return DevbookTabKeys.PersonalTabKey(folder);
    }

    /// <summary>Whether <paramref name="tabKey"/> names a personal tab rather
    /// than a repository folder.</summary>
    public static bool IsPersonalTabKey(string? tabKey) => DevbookTabKeys.IsPersonalTabKey(tabKey);

    /// <summary>
    /// The rail over the personal devbook — the Brain (local ADR 0040 §2): one
    /// root per tab its source answers (<see cref="IDevbookPersonalSource.Tabs"/>),
    /// in that order, keyed <see cref="PersonalTabKey"/>, labelled with the tab's
    /// label, each listing that folder's chapters.
    /// <para>
    /// With <paramref name="showHidden"/> on (Show hidden), the hidden tabs
    /// (<see cref="IDevbookPersonalSource.HiddenTabs"/>) follow every other root,
    /// and every tab lists its dot-entries too. Off, a dot-folder or dot-file — an
    /// editor's or a sync client's own state — is not a chapter and is not listed.
    /// </para>
    /// <para>
    /// Every node's <see cref="DevbookMenuNode.Path"/> is relative to the
    /// devbook's root (<c>projects/plan.md</c>), the way its database names a
    /// chapter, so a panel opens it against the one folder the source resolves
    /// to. A tab whose folder is not there yet is a root that says so rather than
    /// an error. With no folder set, or one that is not there, the tree is empty:
    /// what to say about that is <see cref="IDevbookFolderSource.Resolve"/>'s
    /// message, not a menu row.
    /// </para>
    /// <para>
    /// No generated outline is read: a chapter's place in its tab is its name,
    /// the same order the folder shows in any file browser.
    /// </para>
    /// <para>
    /// With <paramref name="include"/> — the mode's note filter, the Brain's life
    /// lens — a tab lists only the notes it keeps, by path from the root, and a
    /// folder left with none of its notes is not listed; the tabs themselves stay.
    /// </para>
    /// </summary>
    public async Task<DevbookMenuTree> LoadBrainAsync(
        IDevbookPersonalSource source,
        bool showHidden = false,
        CancellationToken cancellationToken = default,
        Func<string, bool>? include = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();

        var location = await source.PrepareListingAsync(source.FolderKey, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!location.Available || location.FullPath is null) return DevbookMenuTree.Empty;

        var tree = source.FileTree(location);
        var root = location.FullPath;

        // On the pool for the reason ReadFolderAsync gives: the pane awaits this
        // on the dispatcher. Reading the tabs is a disk walk of its own too —
        // the source's convention file, then each top folder it probes.
        return await Task.Run(() =>
        {
            IReadOnlyList<DevbookTab> tabs = showHidden ? [.. source.Tabs(), .. source.HiddenTabs()] : source.Tabs();
            return new DevbookMenuTree([.. tabs
                .Select(tab => ReadPersonalTab(tree, root, tab, showHidden, cancellationToken))
                .Select(tab => include is null ? tab : tab with { Children = Kept(tab.Children, include) })]);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The rows <paramref name="include"/> keeps: every note it lets
    /// through, every folder still holding one or whose own row is a note it lets
    /// through (a folder opening on its index note), and every message row.</summary>
    private static IReadOnlyList<DevbookMenuNode> Kept(IReadOnlyList<DevbookMenuNode> nodes, Func<string, bool> include)
    {
        var kept = new List<DevbookMenuNode>(nodes.Count);
        foreach (var node in nodes)
        {
            switch (node.Kind)
            {
                case DevbookMenuNodeKind.File when include(node.Path):
                    kept.Add(node);
                    break;
                case DevbookMenuNodeKind.Folder:
                    var children = Kept(node.Children, include);
                    var ownNote = node.Path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && include(node.Path);
                    if (children.Count > 0 || ownNote) kept.Add(node with { Children = children });
                    break;
                case DevbookMenuNodeKind.Message:
                    kept.Add(node);
                    break;
            }
        }

        return kept;
    }

    private static DevbookMenuNode ReadPersonalTab(IDevbookFileTree tree, string root, DevbookTab tab, bool showHidden, CancellationToken cancellationToken)
    {
        var tabKey = PersonalTabKey(tab.Folder);
        var folder = Path.Combine(root, tab.Folder);
        var hasFolder = tab.ListsFolder && tree.DirectoryExists(folder);
        var excluded = showHidden ? [] : tab.Excluded;

        if (!hasFolder && tab.Chapters is null && tab.MergedFolders.Count == 0 && tab.Groups.Count == 0)
        {
            return new DevbookMenuNode(
                tabKey,
                tab.Label,
                tab.Folder,
                DevbookMenuNodeKind.Folder,
                tabKey,
                [],
                false,
                $"There is no {tab.Folder} folder in the Brain yet.");
        }

        var rows = new List<DevbookMenuNode>();
        if (hasFolder) rows.AddRange(ListPersonalFolder(tree, root, tab.Folder, tabKey, tabKey, excluded, showHidden, cancellationToken));

        // A lens folder's sub-folder named like this area, then — on the Areas
        // tab — the rest of each lens folder: one row each, named after the lens
        // folder, keyed apart so `Work/projects/plan.md` never shares a key with
        // `projects/plan.md` (local ADR 0076 §2).
        foreach (var group in tab.MergedFolders.Concat(tab.Groups))
        {
            if (!tree.DirectoryExists(Path.Combine(root, group.Folder))) continue;

            var groupKey = tabKey + "/@" + group.Folder.ToLowerInvariant();
            var children = ListPersonalFolder(tree, root, group.Folder, groupKey, tabKey, [.. excluded, .. group.Excluded], showHidden, cancellationToken);
            rows.Add(new DevbookMenuNode(groupKey, group.Label, group.Folder, DevbookMenuNodeKind.Folder, tabKey, [.. children], true));
        }

        // A collection's notes filed elsewhere, one row each, by the name on disk
        // (local ADR 0076 §3).
        if (tab.Chapters is { } chapters)
        {
            rows.AddRange(chapters
                .Where(path => !Excluded(path, excluded) && tree.FileExists(Path.Combine(root, path)))
                .Select(path => new DevbookMenuNode(
                    tabKey + "/@" + path.ToLowerInvariant(),
                    FileLabel(path),
                    path,
                    DevbookMenuNodeKind.File,
                    tabKey,
                    [],
                    true)));
        }

        IEnumerable<DevbookMenuNode> ordered = rows;
        if (tab.NewestFirst) ordered = NewestFirst(ordered);

        return new DevbookMenuNode(
            tabKey,
            tab.Label,
            tab.Folder,
            DevbookMenuNodeKind.Folder,
            tabKey,
            [.. ordered],
            true);
    }

    /// <summary>The rows of one folder of a personal tab, keyed under
    /// <paramref name="keyPrefix"/>, re-pathed relative to the devbook's root,
    /// without the <paramref name="excluded"/> folders.</summary>
    private static IEnumerable<DevbookMenuNode> ListPersonalFolder(
        IDevbookFileTree tree,
        string root,
        string relativeFolder,
        string keyPrefix,
        string tabKey,
        IReadOnlyList<string> excluded,
        bool showHidden,
        CancellationToken cancellationToken)
    {
        var folder = Path.Combine(root, relativeFolder);
        var children = EnumerateChildren(tree, folder, folder, tabKey, DevbookMenuOutline.None, cancellationToken, skipDotEntries: !showHidden);
        return Prune(children.Select(child => RebaseOnRoot(child, relativeFolder, keyPrefix)), excluded);
    }

    /// <summary>The rows without those at or under an <paramref name="excluded"/>
    /// folder, at every level.</summary>
    private static IEnumerable<DevbookMenuNode> Prune(IEnumerable<DevbookMenuNode> nodes, IReadOnlyList<string> excluded) =>
        excluded.Count == 0
            ? nodes
            : nodes
                .Where(node => !Excluded(node.Path, excluded))
                .Select(node => node.Children.Count == 0 ? node : node with { Children = [.. Prune(node.Children, excluded)] });

    private static bool Excluded(string path, IReadOnlyList<string> excluded)
    {
        var normalized = path.Replace('\\', '/');
        return excluded.Any(folder =>
            string.Equals(normalized, folder, StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith(folder.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A newest-first tab's rows, newest first at every level ("Journal sorts newest
    /// first", the Devbook vs Brain board). A journal names its entries by date —
    /// <c>2026-10-13.md</c>, or <c>2026/10/13.md</c> — so the name on disk,
    /// descending, is the date descending; nothing is read from the files.
    /// </summary>
    private static IEnumerable<DevbookMenuNode> NewestFirst(IEnumerable<DevbookMenuNode> nodes) =>
        nodes
            .OrderByDescending(node => node.Key[(node.Key.LastIndexOf('/') + 1)..], StringComparer.OrdinalIgnoreCase)
            .Select(node => node.Children.Count == 0 ? node : node with { Children = [.. NewestFirst(node.Children)] });

    /// <summary>A node listed relative to its tab's folder, re-keyed under the
    /// tab's key and re-pathed relative to the devbook's root.</summary>
    private static DevbookMenuNode RebaseOnRoot(DevbookMenuNode node, string tabFolder, string tabKey) => node with
    {
        Key = tabKey + "/" + node.Key,
        Path = tabFolder + "/" + node.Path,
        Children = [.. node.Children.Select(child => RebaseOnRoot(child, tabFolder, tabKey))]
    };

    private async Task<DevbookMenuNode> ReadFolderAsync(DevbookFolderSetting folder, string? repositoryAlias, bool behaviourView, CancellationToken cancellationToken)
    {
        var areaKey = AreaKey(folder.Key);
        var location = await source.PrepareListingAsync(folder.Key, repositoryAlias, cancellationToken).ConfigureAwait(false);

        if (!location.Available || location.FullPath is null)
        {
            return new DevbookMenuNode(areaKey, folder.DisplayName, folder.Key, DevbookMenuNodeKind.Folder, areaKey, [], false, location.Message);
        }

        var tree = source.FileTree(location);
        var fullPath = location.FullPath;

        // The Domain area lists each bounded context by unit (local ADR 0047).
        var domainUnits = string.Equals(areaKey, "domain", StringComparison.Ordinal);

        // The walk itself on the pool. It is a directory listing plus one read of
        // the outline per area, which is small — but the pane awaits it on the
        // dispatcher, and in the desktop host that is the UI thread, so even a
        // small walk there is a pane that opens a beat late.
        return await Task.Run(async () =>
        {
            if (string.Equals(areaKey, "instructions", StringComparison.OrdinalIgnoreCase))
            {
                var roots = EnumerateInstructionRoots(tree, fullPath, areaKey, cancellationToken);
                return new DevbookMenuNode(areaKey, folder.DisplayName, folder.Key, DevbookMenuNodeKind.Folder, areaKey, roots, true);
            }

            // Once per area, not once per directory: the folder's convention and
            // the generated titles are both settled here and handed down the walk.
            var outline = DevbookMenuOutline.Read(fullPath, areaKey);
            var children = EnumerateChildren(tree, fullPath, fullPath, areaKey, outline, cancellationToken, domainUnits: domainUnits, behaviourView: behaviourView);
            if (domainUnits) children = await WithContextMapRowAsync(tree, children, fullPath, areaKey, cancellationToken).ConfigureAwait(false);
            return new DevbookMenuNode(areaKey, folder.DisplayName, folder.Key, DevbookMenuNodeKind.Folder, areaKey, children, true);
        }, cancellationToken).ConfigureAwait(false);
    }

    private static IReadOnlyList<DevbookMenuNode> EnumerateInstructionRoots(
        IDevbookFileTree tree,
        string repositoryRoot,
        string areaKey,
        CancellationToken cancellationToken)
    {
        var roots = new List<DevbookMenuNode>();
        AddInstructionRoot(tree, roots, repositoryRoot, ".github", ".github", areaKey, cancellationToken);
        AddInstructionRoot(tree, roots, repositoryRoot, ".claude", ".claude", areaKey, cancellationToken);
        AddInstructionRoot(tree, roots, repositoryRoot, ".agent", ".agent", areaKey, cancellationToken, fallbackRelativePath: ".agents");
        AddRootInstructionFiles(tree, roots, repositoryRoot, areaKey);
        return roots;
    }

    /// <summary>
    /// The instruction files that live at the root, as leaves beside the folders.
    ///
    /// <para>Without these the menu offers three folders and nothing else, so
    /// <c>CLAUDE.md</c> - which discovery reads and the loading comparison lists -
    /// has no row to click. The names come from discovery rather than from a
    /// second list here, because two lists is how a menu starts disagreeing with
    /// what the panel beside it can open.</para>
    /// <para>Last, after the folders: they are the structure, and a handful of
    /// loose files reads as a footnote to it rather than as a peer.</para>
    /// </summary>
    private static void AddRootInstructionFiles(IDevbookFileTree tree, List<DevbookMenuNode> roots, string repositoryRoot, string areaKey)
    {
        foreach (var name in DevbookInstructionSources.RootFileNames)
        {
            var fullPath = Path.Combine(repositoryRoot, name);
            if (!tree.FileExists(fullPath)) continue;

            roots.Add(new DevbookMenuNode(
                Key(repositoryRoot, fullPath),
                FileLabel(fullPath),
                RelativePath(repositoryRoot, fullPath),
                DevbookMenuNodeKind.File,
                areaKey,
                [],
                true));
        }
    }

    private static void AddInstructionRoot(
        IDevbookFileTree tree,
        List<DevbookMenuNode> roots,
        string repositoryRoot,
        string displayPath,
        string relativePath,
        string areaKey,
        CancellationToken cancellationToken,
        string? fallbackRelativePath = null)
    {
        var fullPath = Path.Combine(repositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var nodePath = relativePath;
        if (!tree.DirectoryExists(fullPath) && fallbackRelativePath is not null)
        {
            fullPath = Path.Combine(repositoryRoot, fallbackRelativePath.Replace('/', Path.DirectorySeparatorChar));
            nodePath = tree.DirectoryExists(fullPath) ? fallbackRelativePath : relativePath;
        }

        var available = tree.DirectoryExists(fullPath);
        var children = available
            ? EnumerateInstructionChildren(tree, repositoryRoot, fullPath, displayPath, nodePath, areaKey, cancellationToken)
            : [];
        roots.Add(new DevbookMenuNode(areaKey, displayPath, displayPath, DevbookMenuNodeKind.Folder, areaKey, children, available));
    }


    private static IReadOnlyList<DevbookMenuNode> EnumerateInstructionChildren(
        IDevbookFileTree tree,
        string repositoryRoot,
        string directory,
        string displayRoot,
        string sourceRoot,
        string areaKey,
        CancellationToken cancellationToken)
    {
        // No outline: the instruction area is assembled out of agent folders
        // rather than being a devbook folder with a reading order of its own.
        // Pruned as it descends, by the same rule discovery walks by: `.claude`
        // holds Claude Code's worktrees, and each is a whole checkout.
        var nodes = EnumerateChildren(
            tree,
            repositoryRoot,
            directory,
            areaKey,
            DevbookMenuOutline.None,
            cancellationToken,
            includeAllFiles: true,
            descends: path => DevbookInstructionSources.Descends(repositoryRoot, path));
        return nodes.Select(node => RewriteInstructionPath(node, displayRoot, sourceRoot)).ToList();
    }

    private static DevbookMenuNode RewriteInstructionPath(DevbookMenuNode node, string displayRoot, string sourceRoot)
    {
        var displayPath = RewriteInstructionPath(node.Path, displayRoot, sourceRoot);
        return node with
        {
            Key = RewriteInstructionPath(node.Key, displayRoot, sourceRoot).ToLowerInvariant(),
            Path = displayPath,
            Children = node.Children.Select(child => RewriteInstructionPath(child, displayRoot, sourceRoot)).ToList()
        };
    }

    private static string RewriteInstructionPath(string path, string displayRoot, string sourceRoot) =>
        path.StartsWith(sourceRoot, StringComparison.OrdinalIgnoreCase)
            ? displayRoot + path[sourceRoot.Length..]
            : path;
    private static IReadOnlyList<DevbookMenuNode> EnumerateChildren(
        IDevbookFileTree tree,
        string root,
        string directory,
        string areaKey,
        DevbookMenuOutline outline,
        CancellationToken cancellationToken,
        bool includeAllFiles = false,
        bool skipDotEntries = false,
        bool domainUnits = false,
        Func<string, bool>? descends = null,
        bool behaviourView = false)
    {
        cancellationToken.ThrowIfCancellationRequested();

        bool Listed(string path)
        {
            var name = Path.GetFileName(path);
            return !name.StartsWith('_') && !(skipDotEntries && name.StartsWith('.'));
        }

        try
        {
            var directories = tree.EnumerateDirectories(directory)
                .Where(Listed)
                .Where(path => descends is null || descends(path))
                .Select(path => (DiskPath: path, Node: new DevbookMenuNode(
                    Key(root, path),
                    Humanize(Path.GetFileName(path)),
                    DirectoryNodePath(tree, areaKey, root, path),
                    DevbookMenuNodeKind.Folder,
                    areaKey,
                    EnumerateChildren(tree, root, path, areaKey, outline, cancellationToken, includeAllFiles, skipDotEntries, domainUnits, descends, behaviourView),
                    true)));

            // The file the directory's own row opens is not listed again beneath it.
            var isRoot = string.Equals(root, directory, StringComparison.OrdinalIgnoreCase);
            var indexPath = isRoot ? null : IndexMarkdownPath(tree, areaKey, root, directory);
            var files = tree.EnumerateFiles(directory, includeAllFiles ? "*" : "*.md")
                .Where(Listed)
                .Where(path => isRoot || (!IsIndexMarkdown(path) && !string.Equals(path, indexPath, StringComparison.OrdinalIgnoreCase)))
                .Select(path => (DiskPath: path, Node: new DevbookMenuNode(
                    Key(root, path),
                    FileLabel(path, areaKey),
                    RelativePath(root, path),
                    DevbookMenuNodeKind.File,
                    areaKey,
                    [],
                    true)));

            // The node's own Path is not the name to look either answer up by: a
            // directory holding an index.md reports that file as its path, so the
            // name on disk is carried alongside it.
            if (domainUnits && IsBoundedContextDirectory(root, directory))
            {
                return ContextUnits(root, directory, areaKey, outline, [.. directories], [.. files], behaviourView);
            }

            var relativeDirectory = RelativeDirectory(root, directory);
            var entries = directories.Concat(files).ToList();
            var names = entries.Select(entry => Path.GetFileName(entry.DiskPath)).ToList();

            return Label(
                Order(
                    entries,
                    outline.Order(relativeDirectory, names),
                    outline.RootDocument(relativeDirectory, names),
                    areaKey,
                    root,
                    directory),
                outline,
                relativeDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            return
            [
                new DevbookMenuNode(
                    Key(root, directory) + ":unavailable",
                    "Unable to read folder",
                    RelativePath(root, directory),
                    DevbookMenuNodeKind.Message,
                    areaKey,
                    [],
                    false,
                    ex.Message)
            ];
        }
    }

    /// <summary>
    /// The Domain area's Context map row, kept once <c>context-map.md</c> is gone:
    /// devbook contract 39 moves the map into the C4 workspace, and the page that
    /// draws it reads the workspace (<see cref="DomainContextMapSource"/>), so the row
    /// opens the same page on the same path with no file behind it. Only a folder with
    /// a map to draw gets one: the architecture folder's workspace beside it, two
    /// bounded contexts or more — one is a map of one card — and one of them naming its
    /// element in <c>c4</c>.
    /// </summary>
    private static async Task<IReadOnlyList<DevbookMenuNode>> WithContextMapRowAsync(
        IDevbookFileTree tree,
        IReadOnlyList<DevbookMenuNode> children,
        string root,
        string areaKey,
        CancellationToken cancellationToken)
    {
        const string file = ContextMapRowPath;
        if (children.Any(child => string.Equals(child.Path, file, StringComparison.OrdinalIgnoreCase))) return children;
        var contexts = children.Where(child => IsBoundedContext(tree, root, child)).ToList();
        if (contexts.Count < 2 || !HasWorkspaceBeside(tree, root)) return children;
        if (!await AnyMayNameElementAsync(contexts, root, cancellationToken).ConfigureAwait(false)) return children;

        var path = Path.Combine(root, file);
        return [new DevbookMenuNode(Key(root, path), FileLabel(path, areaKey), file, DevbookMenuNodeKind.File, areaKey, [], true), .. children];
    }

    /// <summary>Whether a row of the Domain root is a bounded context: a folder with a
    /// chapter in it, whether or not the chapter draws a row. A dot-folder is an
    /// editor's or a sync client's, and the walk lists no underscored one.</summary>
    private static bool IsBoundedContext(IDevbookFileTree tree, string root, DevbookMenuNode node)
    {
        if (node.Kind != DevbookMenuNodeKind.Folder || node.Path.StartsWith('.')) return false;

        try
        {
            // A context with a context.md has that file's path, not the folder's.
            return tree.EnumerateFiles(Path.Combine(root, node.Path.Split('/')[0]), "*.md").Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether a context's <c>context.md</c> names an element in its file-level
    /// <c>c4</c>, read until one does — or may: a file that will not read, as a branch's
    /// listed but not yet fetched one, rules nothing out. Read from the chapters because
    /// no listing holds the field, and only once <c>context-map.md</c> is gone.
    /// </summary>
    private static async Task<bool> AnyMayNameElementAsync(IEnumerable<DevbookMenuNode> contexts, string root, CancellationToken cancellationToken)
    {
        var unread = false;

        // A context's row opens its context.md when it has one.
        foreach (var context in contexts.Where(context => IsContextMarkdown(context.Path)))
        {
            try
            {
                var text = await DevbookChapterFileReader.Disk.ReadAllTextAsync(Path.Combine(root, context.Path), cancellationToken).ConfigureAwait(false);
                var title = DevbookMarkdownParser.ReadHeadings(text).FirstOrDefault(heading => heading.Level == 1);
                if (title is { Metadata.C4.Count: > 0 }) return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                unread = true;
            }
        }

        return unread;
    }

    /// <summary>Whether the architecture folder beside a domain folder holds
    /// <c>workspace.dsl</c>: <c>.devbook/arc42/</c> beside <c>.devbook/domain/</c>, or
    /// the legacy <c>.arc42/</c> beside <c>.domain/</c>.</summary>
    private static bool HasWorkspaceBeside(IDevbookFileTree tree, string domainRoot)
    {
        var full = Path.GetFullPath(domainRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (Path.GetDirectoryName(full) is not { } parent) return false;
        return tree.FileExists(Path.Combine(parent, "arc42", C4DevbookStore.WorkspaceFile))
            || tree.FileExists(Path.Combine(parent, ".arc42", C4DevbookStore.WorkspaceFile));
    }

    internal static string AreaKey(string folderKey) => DevbookTabKeys.AreaKey(folderKey);

    /// <summary>
    /// One level of the rail in reading order: the entries in the order the
    /// folder convention reads them (<see cref="DevbookReadingConvention"/>, from
    /// their names alone), then anything it did not place, in the order the rail
    /// has always sorted them.
    ///
    /// <para>A directory the convention has no entry for keeps that sort alone —
    /// which is <c>arc42</c>, whose numbered chapters sequence themselves, whose
    /// <c>building-blocks</c> folder belongs at 05.5 and whose two record folders
    /// belong at 09.5 and 11.5, and anything below a bounded
    /// context. That is rung five of ADR 0004's ladder: no convention has to read
    /// exactly as it did before there was one. A <c>_reading-order.json</c> is
    /// never read (local ADR 0016).</para>
    ///
    /// <para>Except for its root document: <paramref name="rootDocument"/> —
    /// <c>arc42/adr/README.md</c> — still opens such a directory, as the
    /// database outline has it, and everything after it keeps the rail's
    /// sort.</para>
    /// </summary>
    private static List<(string DiskPath, DevbookMenuNode Node)> Order(
        List<(string DiskPath, DevbookMenuNode Node)> entries,
        IReadOnlyList<string> declared,
        string? rootDocument,
        string areaKey,
        string root,
        string directory)
    {
        var alphabetical = entries
            .OrderBy(entry => SortKey(areaKey, root, directory, entry.Node), StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Node.Label, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (declared.Count == 0)
        {
            if (rootDocument is null) return alphabetical;

            bool IsRoot((string DiskPath, DevbookMenuNode Node) entry) =>
                entry.Node.Kind == DevbookMenuNodeKind.File
                && string.Equals(Path.GetFileName(entry.DiskPath), rootDocument, StringComparison.OrdinalIgnoreCase);

            return [.. alphabetical.Where(IsRoot), .. alphabetical.Where(entry => !IsRoot(entry))];
        }

        var ordinals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < declared.Count; index++) ordinals.TryAdd(declared[index], index);

        // A declared name with nothing on disk behind it never reached the list
        // above, so it simply draws no row.
        return
        [
            .. alphabetical
                .Where(entry => ordinals.ContainsKey(Path.GetFileName(entry.DiskPath)))
                .OrderBy(entry => ordinals[Path.GetFileName(entry.DiskPath)]),
            .. alphabetical.Where(entry => !ordinals.ContainsKey(Path.GetFileName(entry.DiskPath)))
        ];
    }

    /// <summary>
    /// The rail's row labels, taking a chapter's real title from the generated
    /// outline only where it still tells one row from another.
    ///
    /// <para>The outline knows that <c>dev-pc-management</c> is "Dev PC
    /// Management", which a title-cased filename cannot say. It also knows that every document
    /// inside a bounded context carries the context's own H1, so a rail that took
    /// every title would replace six distinguishable rows with six called
    /// "Inbox". A title is therefore adopted only when no sibling's title and no
    /// sibling's filename label already claims it — whatever a level adopts, its
    /// rows still tell each other apart.</para>
    /// </summary>
    private static IReadOnlyList<DevbookMenuNode> Label(
        List<(string DiskPath, DevbookMenuNode Node)> ordered,
        DevbookMenuOutline outline,
        string relativeDirectory)
    {
        var titles = ordered
            .Select(entry => outline.TryTitle(relativeDirectory, Path.GetFileName(entry.DiskPath), out var title) ? title : null)
            .ToList();

        var nodes = new List<DevbookMenuNode>(ordered.Count);

        for (var index = 0; index < ordered.Count; index++)
        {
            var title = titles[index];
            var position = index;
            var distinguishes = title is not null
                && !ordered.Where((_, other) => other != position)
                    .Any(entry => string.Equals(entry.Node.Label, title, StringComparison.OrdinalIgnoreCase))
                && !titles.Where((_, other) => other != position)
                    .Any(other => string.Equals(other, title, StringComparison.OrdinalIgnoreCase));

            nodes.Add(distinguishes ? ordered[index].Node with { Label = title! } : ordered[index].Node);
        }

        return nodes;
    }

    /// <summary>Where a directory sits inside the devbook folder, as the
    /// reading convention and the generated outline both key it: empty at the
    /// folder's own root, <c>/</c>-separated below it.</summary>
    private static string RelativeDirectory(string root, string directory)
    {
        var relative = Path.GetRelativePath(root, directory).Replace(Path.DirectorySeparatorChar, '/');
        return relative == "." ? string.Empty : relative;
    }

    private static string SortKey(string areaKey, string root, string directory, DevbookMenuNode node)
    {
        if (string.Equals(root, directory, StringComparison.OrdinalIgnoreCase))
        {
            // A folder's README is its opening chapter, not the entry between
            // "interaction-guidelines" and "typography" that its name sorts it
            // to. Only at the root, because a README further down describes the
            // folder it sits in rather than the area.
            if (string.Equals(node.Path, "README.md", StringComparison.OrdinalIgnoreCase))
            {
                return "00-README.md";
            }

            if (string.Equals(areaKey, "domain", StringComparison.OrdinalIgnoreCase)
                && string.Equals(node.Path, ContextMapRowPath, StringComparison.OrdinalIgnoreCase))
            {
                return "00-" + ContextMapRowPath;
            }

            // `.ai` declares no order: its root is the adoption map by convention
            // and its stage files are numbered, so the map goes ahead of `01-` and
            // `concepts.md` falls in after the flow on its own name.
            if (string.Equals(areaKey, "ai", StringComparison.OrdinalIgnoreCase)
                && string.Equals(node.Path, DocumentDevbookFolder.Ai.RootDocument, StringComparison.OrdinalIgnoreCase))
            {
                return "00-" + DocumentDevbookFolder.Ai.RootDocument;
            }

            // arc42's unnumbered folders each carry the detail behind one numbered
            // chapter, so each reads straight after that chapter.
            if (string.Equals(areaKey, "arc42", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(node.Path, "building-blocks", StringComparison.OrdinalIgnoreCase)) return "05.5-building-blocks";
                if (string.Equals(node.Path, "adr", StringComparison.OrdinalIgnoreCase)) return "09.5-adr";
                if (string.Equals(node.Path, "tdr", StringComparison.OrdinalIgnoreCase)) return "11.5-tdr";
            }
        }

        return node.Path;
    }

    private static string DirectoryNodePath(IDevbookFileTree tree, string areaKey, string root, string directory)
    {
        var indexPath = IndexMarkdownPath(tree, areaKey, root, directory);
        return indexPath is null ? RelativePath(root, directory) : RelativePath(root, indexPath);
    }

    /// <summary>
    /// The file a directory's own row opens: its <c>index.md</c>, and for a
    /// bounded context — a directory directly under <c>.domain</c> — its
    /// <c>context.md</c> ahead of that. <c>context.md</c> is the context's root
    /// document, so the context row is the way into it and every other file in
    /// the context reads as one of its subpages.
    /// </summary>
    private static string? IndexMarkdownPath(IDevbookFileTree tree, string areaKey, string root, string directory)
    {
        try
        {
            var files = tree.EnumerateFiles(directory, "*.md").ToList();
            var isBoundedContext = string.Equals(areaKey, "domain", StringComparison.OrdinalIgnoreCase)
                && IsBoundedContextDirectory(root, directory);

            return (isBoundedContext ? files.FirstOrDefault(IsContextMarkdown) : null)
                ?? files.FirstOrDefault(IsIndexMarkdown);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static bool IsIndexMarkdown(string path) => string.Equals(Path.GetFileName(path), "index.md", StringComparison.OrdinalIgnoreCase);

    private static bool IsContextMarkdown(string path) => string.Equals(Path.GetFileName(path), "context.md", StringComparison.OrdinalIgnoreCase);

    private static string Key(string root, string path) => RelativePath(root, path).Replace('\\', '/').ToLowerInvariant();

    private static string RelativePath(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
        return relative == "." ? Path.GetFileName(root) : relative;
    }

    private static string FileLabel(string path, string? areaKey = null)
    {
        if (areaKey == "domain" && InvariantsSubpageLabel(path) is { } subpage) return subpage;

        var name = Path.GetFileNameWithoutExtension(path);
        return name.Equals("README", StringComparison.OrdinalIgnoreCase) ? "README" : Humanize(name);
    }

    /// <summary>
    /// A domain page's invariants subpage (contract 17), labelled by what it
    /// holds: <c>domain.invariants.md</c> is "Invariants" and
    /// <c>domain.order.invariants.md</c> "Order invariants". Title-casing the
    /// filename drew them as "Domain.invariants", and their <c># Invariants</c>
    /// titles (contract 18) are one word shared by every subpage, so neither
    /// tells the rows apart the way this does. Null for any other file.
    /// </summary>
    private static string? InvariantsSubpageLabel(string path)
    {
        if (!DomainDevbookStore.IsInvariantsSubpage(path)) return null;

        var stem = Path.GetFileName(path)[..^".invariants.md".Length];
        var dot = stem.IndexOf('.');
        return dot < 0 ? "Invariants" : $"{Humanize(stem[(dot + 1)..])} invariants";
    }

    /// <summary>Name segments that are acronyms rather than words, so a folder
    /// called "adr" reads as ADR instead of Adr. Deliberately only the segments
    /// the devbook folders actually use — anything else keeps title case
    /// rather than being shouted on a guess.</summary>
    private static readonly HashSet<string> Acronyms = new(StringComparer.OrdinalIgnoreCase) { "adr", "tdr" };

    private static string Humanize(string text) => string.Join(' ', text
        .Replace('_', '-')
        .Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(Titlecase));

    private static string Titlecase(string word) => word.Length == 0
        ? word
        : Acronyms.Contains(word)
            ? word.ToUpperInvariant()
            : char.ToUpperInvariant(word[0]) + word[1..];
}

public sealed record DevbookMenuTree(IReadOnlyList<DevbookMenuNode> Roots)
{
    public static DevbookMenuTree Empty { get; } = new([]);
}

public sealed record DevbookMenuNode(
    string Key,
    string Label,
    string Path,
    DevbookMenuNodeKind Kind,
    string AreaKey,
    IReadOnlyList<DevbookMenuNode> Children,
    bool Available,
    string? Message = null)
{
    public bool HasChildren => Children.Count > 0;

    /// <summary>The number the row shows beside its label, or null for none —
    /// how many pages a kind's row holds in the Domain view (local ADR 0047).</summary>
    public int? Count { get; init; }
}

public enum DevbookMenuNodeKind
{
    Folder,
    File,
    Message
}
