using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Brain.Abstractions;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// Resolves the Brain — the person's own notes, one folder outside every
/// repository (local ADR 0026) — as one devbook folder keyed
/// <see cref="BrainConventions.FolderKey"/>.
///
/// <para>It sits beside <c>DevbookFolderSource</c> rather than inside it
/// because the Brain shares none of a repository's machinery: no settings row per
/// folder, no clone or branch, no snapshot cache. It is always a local folder and
/// always editable, so the location it answers carries
/// <see cref="DevbookSourceKind.LocalFolder"/> and the panels offer the editor on
/// every note. Its folder is its own root, and the areas inside it are the ones its
/// <c>CONVENTIONS.md</c> declares, then the other top folders holding a note, minus
/// the ignored ones (<see cref="BrainConventions"/>) — the same set the database
/// builder reads under <see cref="BrainCorpusProfile"/>.</para>
///
/// <para>The Brain's folder is asked of <c>brainFolder</c> on every resolve, so a
/// setting that changes takes effect at once; whoever owns that setting calls
/// <see cref="NotifyContentChanged"/> when it does, and open panels reload. An
/// unset or missing folder is an ordinary answer — unavailable, with words that
/// say what to do — never an exception.</para>
///
/// <para>The Brain answers the unscoped question: no alias, or the empty alias
/// that the shell stores for the Brain scope (local ADR 0027 §5). A repository
/// alias is a repository's question, and this source has no folders for it.</para>
/// </summary>
public sealed class BrainFolderSource : IBrainFolderSource, IDevbookPersonalSource
{
    /// <summary>What the location says while no Brain folder is set.</summary>
    public const string NoBrainFolder = BrainRefusals.NoBrainFolder;

    /// <summary>What the scope label of every Brain location reads.</summary>
    public const string ScopeLabel = BrainConventions.ScopeLabel;

    private readonly Func<string?> _brainFolder;

    public BrainFolderSource(Func<string?> brainFolder)
    {
        ArgumentNullException.ThrowIfNull(brainFolder);
        _brainFolder = brainFolder;
    }

    /// <summary>The one folder setting the Brain has: keyed
    /// <see cref="BrainConventions.FolderKey"/>, its own root, never overridden.
    /// The assistant tools, which reference no adapter, spell the same value as
    /// their fallback.</summary>
    public static DevbookFolderSetting Folder { get; } =
        new(BrainConventions.FolderKey, BrainConventions.ScopeLabel, string.Empty, SupportsPathOverride: false);

    /// <summary>Raised for both ports: the Brain's and Devbook's personal
    /// source are one folder, so they change together.</summary>
    public event Action? Changed;

    public void NotifyContentChanged() => Changed?.Invoke();

    /// <summary>The Brain's absolute folder, or null while none is set or the
    /// setting is not a usable path.</summary>
    public string? BrainRoot => RootFor(_brainFolder());

    /// <inheritdoc />
    public bool BrainFolderPresent() => BrainRoot is { } root && Directory.Exists(root);

    /// <inheritdoc />
    public string FolderKey => BrainConventions.FolderKey;

    /// <inheritdoc />
    public string? Root => BrainRoot;

    /// <inheritdoc />
    public bool RootPresent() => BrainFolderPresent();

    /// <summary>The Brain's tabs (<see cref="BrainConventions.ReadLayout"/>, local
    /// ADR 0076): its areas, a lens folder's sub-folders merged into the area they
    /// name and the rest grouped under Areas, then — after a divider — one tab per
    /// collection, listing every note of its <c>type</c> the Brain's database
    /// knows, beside the folder named after it. A dated tab lists newest
    /// first.</summary>
    public IReadOnlyList<DevbookTab> Tabs()
    {
        var root = BrainRoot;
        return ToTabs(BrainConventions.ReadLayout(root), root is null ? [] : NoteTypes(root));
    }

    /// <summary>The tabs over <paramref name="layout"/>, each collection listing
    /// the notes of <paramref name="noteTypes"/> whose type names it — one value of
    /// a list-valued <c>type</c> is enough (<see cref="BrainConventions.HasType"/>) —
    /// outside its own folder. A note under a deeper ignored folder is listed too
    /// and left to the tab's <see cref="DevbookTab.Excluded"/>, so the menu hides it
    /// as it hides it in an area tab, and <b>Show hidden</b> brings it back.</summary>
    internal static DevbookTab[] ToTabs(BrainLayout layout, IReadOnlyList<DevbookFileKindRow> noteTypes)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(noteTypes);

        var excluded = layout.IgnoredPaths;
        var tabs = new List<DevbookTab>(layout.Areas.Count + layout.Collections.Count);

        foreach (var tab in layout.Areas)
        {
            tabs.Add(new DevbookTab(tab.Area.Folder, tab.Area.Name, BrainConventions.IsDated(tab.Area))
            {
                MergedFolders = [.. tab.MergedFolders.Select(folder => new DevbookTabGroup(BrainConventions.NameFor(folder.Split('/')[0]), folder, []))],
                Groups = [.. tab.LensGroups.Select(group => new DevbookTabGroup(group.Name, group.Folder, group.Excluded))],
                Excluded = excluded
            });
        }

        foreach (var (collection, index) in layout.Collections.Select((collection, index) => (collection, index)))
        {
            var folder = collection.Folder;
            var chapters = noteTypes
                .Where(note => BrainConventions.HasType(note.Kind, collection.Collection.Type))
                .Select(note => note.Path.Replace('\\', '/'))
                .Where(path => folder is null || !Under(path, folder))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            tabs.Add(new DevbookTab(folder ?? CollectionKey(collection.Collection), collection.Collection.Name, collection.Collection.Dated)
            {
                Chapters = chapters,
                NoteType = collection.Collection.Type,
                Excluded = excluded,
                StartsGroup = index == 0,
                ListsFolder = folder is not null
            });
        }

        return [.. tabs];
    }

    /// <summary>The key a collection with no folder of its own is a tab under:
    /// its name, in lower case, spaces as hyphens.</summary>
    private static string CollectionKey(BrainCollection collection) =>
        collection.Name.Trim().ToLowerInvariant().Replace(' ', '-');

    private static bool Under(string path, string folder) =>
        path.StartsWith(folder.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Every note's <c>type</c> the Brain's database holds; none while it
    /// is not built yet, busy or unreadable — a collection then lists its folder
    /// alone until the build lands and raises <see cref="Changed"/>.</summary>
    private static IReadOnlyList<DevbookFileKindRow> NoteTypes(string root) =>
        NoteTypesAt(BrainDatabaseLocation.ForBrainFolder(root));

    /// <summary>Every note's <c>type</c> the database at <paramref name="databasePath"/>
    /// holds; none while there is none or it will not answer.</summary>
    internal static IReadOnlyList<DevbookFileKindRow> NoteTypesAt(string? databasePath)
    {
        try
        {
            using var database = DevbookDatabase.TryOpen(databasePath);
            return database?.FileKinds() ?? [];
        }
        catch (Exception exception) when (exception is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The hidden folders as Devbook's tabs (<see cref="HiddenAreas"/>).</summary>
    public IReadOnlyList<DevbookTab> HiddenTabs() => ToTabs(HiddenAreas());

    /// <summary>The conflict copies as Devbook's pairs (<see cref="ConflictCopies"/>).</summary>
    public IReadOnlyList<DevbookConflictPair> ConflictPairs() =>
        ConflictCopies().Select(copy => new DevbookConflictPair(copy.Original, copy.Copy)).ToArray();

    private static DevbookTab[] ToTabs(IReadOnlyList<BrainArea> areas) =>
        areas.Select(area => new DevbookTab(area.Folder, area.Name, BrainConventions.IsDated(area))).ToArray();

    /// <summary>A configured folder as an absolute root, or null when it is blank,
    /// relative — which would resolve against wherever the process happens to
    /// run — or not a valid path.</summary>
    private static string? RootFor(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured)) return null;

        try
        {
            var trimmed = configured.Trim();
            return Path.IsPathFullyQualified(trimmed) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed)) : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<BrainArea> Areas() => BrainConventions.Read(BrainRoot);

    /// <inheritdoc />
    public IReadOnlyList<BrainArea> HiddenAreas() => BrainConventions.Hidden(BrainRoot);

    /// <summary>The OneDrive conflict pairs among the Brain's notes, by name
    /// alone (<see cref="BrainConflictCopies"/>): a listing, never a read of a
    /// note and never a write. A dot-folder — <c>.obsidian</c>, <c>.trash</c> —
    /// holds no note and is not walked.</summary>
    public IReadOnlyList<BrainConflictCopy> ConflictCopies()
    {
        if (BrainRoot is not { } root || !Directory.Exists(root)) return [];

        try
        {
            return BrainConflictCopies.Find(Notes(root, root));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A folder that cannot be listed has no pair the pane could show.
            return [];
        }
    }

    private static IEnumerable<string> Notes(string root, string directory)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true };

        foreach (var file in Directory.EnumerateFiles(directory, "*.md", options))
        {
            yield return Path.GetRelativePath(root, file);
        }

        foreach (var child in Directory.EnumerateDirectories(directory, "*", options))
        {
            if (Path.GetFileName(child).StartsWith('.')) continue;

            foreach (var note in Notes(root, child)) yield return note;
        }
    }

    public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) =>
        IsBrainScope(repositoryAlias) ? [Folder] : [];

    public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        if (!string.Equals(key, BrainConventions.FolderKey, StringComparison.OrdinalIgnoreCase))
        {
            return DevbookFolderLocation.Unavailable(key, $"The Brain has no {key} devbook folder.", scopeLabel: ScopeLabel);
        }

        if (!IsBrainScope(repositoryAlias))
        {
            return DevbookFolderLocation.Unavailable(key, $"{repositoryAlias} is a repository; its devbook is not the Brain.", scopeLabel: ScopeLabel);
        }

        var configured = _brainFolder();
        if (string.IsNullOrWhiteSpace(configured))
        {
            return DevbookFolderLocation.Unavailable(BrainConventions.FolderKey, NoBrainFolder, folder: Folder, scopeLabel: ScopeLabel);
        }

        if (RootFor(configured) is not { } root)
        {
            return DevbookFolderLocation.Unavailable(
                BrainConventions.FolderKey,
                $"The Brain folder path is not valid: {configured}",
                folder: Folder,
                scopeLabel: ScopeLabel);
        }

        var folder = Folder with { Path = root };
        if (!Directory.Exists(root))
        {
            return DevbookFolderLocation.Unavailable(
                BrainConventions.FolderKey,
                $"The Brain folder was not found at {root}.",
                folder: folder,
                fullPath: root,
                rootPath: root,
                scopeLabel: ScopeLabel);
        }

        // Recorded so a reader handed this folder opens the Brain's own database —
        // its folder is its root, not a folder one below one — and the refresher
        // builds it under the Brain's convention.
        BrainDatabaseLocation.RegisterBrainRoot(root);

        return new DevbookFolderLocation(
            BrainConventions.FolderKey,
            true,
            null,
            null,
            folder,
            root,
            root,
            ScopeLabel,
            null,
            DevbookSourceKind.LocalFolder);
    }

    /// <summary>Whether <paramref name="repositoryAlias"/> names the Brain's
    /// scope: none, or the reserved empty value.</summary>
    private static bool IsBrainScope(string? repositoryAlias) => string.IsNullOrWhiteSpace(repositoryAlias);
}
