namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// One devbook beside the repositories': unscoped, always editable, kept in one
/// local folder outside every repository. Another context answers it (local ADR
/// 0040 §2); Devbook only reads it, through this port, and shows its top folders
/// as tabs.
///
/// <para>Registered on its own — never as a second <see cref="IDevbookFolderSource"/>,
/// which would replace the repository source every search, reference and
/// annotation reader resolves. The pane asks this one for the personal devbook
/// and the other for a repository.</para>
///
/// <para><see cref="IDevbookFolderSource.Changed"/> is raised when the folder
/// setting moves and after the devbook's database was rebuilt, so an open pane
/// reloads without a restart.</para>
/// </summary>
public interface IDevbookPersonalSource : IDevbookFolderSource
{
    /// <summary>The key <see cref="IDevbookFolderSource.Resolve"/> answers this
    /// devbook under.</summary>
    string FolderKey { get; }

    /// <summary>The devbook's absolute folder, or null while none is set or the
    /// setting is not a usable path. Set does not mean present: the folder may be
    /// missing, which <see cref="IDevbookFolderSource.Resolve"/> says in
    /// words.</summary>
    string? Root { get; }

    /// <summary>Whether <see cref="Root"/> is set and the folder is there now: one
    /// look at the disk, no read of a chapter.</summary>
    bool RootPresent();

    /// <summary>The tabs the pane shows, in order. Walks the folder's names, so a
    /// screen asks it off its render thread.</summary>
    IReadOnlyList<DevbookTab> Tabs();

    /// <summary>What <b>Show hidden</b> adds after <see cref="Tabs"/>. Empty while
    /// there are none, no folder is set or the folder is missing.</summary>
    IReadOnlyList<DevbookTab> HiddenTabs();

    /// <summary>The sync conflict copies in the folder, read only — neither file is
    /// ever changed. A folder walk; empty while no folder is set or the folder is
    /// missing.</summary>
    IReadOnlyList<DevbookConflictPair> ConflictPairs();
}

/// <summary>One tab of a <see cref="IDevbookPersonalSource"/>: a top folder and what
/// it is labelled.</summary>
/// <param name="Folder">The folder, relative to the devbook's root.</param>
/// <param name="Label">What the tab reads.</param>
/// <param name="NewestFirst">Whether the tab lists its chapters newest first rather
/// than in reading order.</param>
public sealed record DevbookTab(string Folder, string Label, bool NewestFirst = false)
{
    /// <summary>Other folders, relative to the devbook's root, whose chapters list
    /// in this tab beside its own folder's, each as a row named after the folder
    /// it sits in — <c>Work/projects</c> in Projects. Empty for none.</summary>
    public IReadOnlyList<DevbookTabGroup> MergedFolders { get; init; } = [];

    /// <summary>Folders, relative to the devbook's root, whose chapters this tab
    /// lists as one group each, under the group's label. Empty for none.</summary>
    public IReadOnlyList<DevbookTabGroup> Groups { get; init; } = [];

    /// <summary>Folders, relative to the devbook's root, no tab lists while hidden
    /// folders are hidden — <c>archive/processed</c>.</summary>
    public IReadOnlyList<string> Excluded { get; init; } = [];

    /// <summary>The chapters, relative to the devbook's root, a tab that is a
    /// collection lists beside its folder's — null for a tab over a folder alone.
    /// A collection's <see cref="Folder"/> need not exist.</summary>
    public IReadOnlyList<string>? Chapters { get; init; }

    /// <summary>The note <c>type</c> a collection tab gathers — <c>book</c> for
    /// Books — or null for a tab over a folder.</summary>
    public string? NoteType { get; init; }

    /// <summary>Whether a divider comes before this tab: the first of a group of
    /// tabs of another kind, such as the first collection after the areas.</summary>
    public bool StartsGroup { get; init; }

    /// <summary>Whether the tab lists its <see cref="Folder"/>. False for a
    /// collection with no folder of its own, whose <see cref="Folder"/> is only
    /// its key and lists nothing even when a folder of that name exists.</summary>
    public bool ListsFolder { get; init; } = true;
}

/// <summary>A folder a <see cref="DevbookTab"/> lists beside its own, under
/// <paramref name="Label"/>, without the <paramref name="Excluded"/> folders
/// (each relative to the devbook's root).</summary>
public sealed record DevbookTabGroup(string Label, string Folder, IReadOnlyList<string> Excluded);

/// <summary>A sync conflict pair in a <see cref="IDevbookPersonalSource"/>: the
/// original file and the copy beside it, both relative to the devbook's
/// root.</summary>
/// <param name="Original">The file the copy conflicts with.</param>
/// <param name="Copy">The conflict copy.</param>
public sealed record DevbookConflictPair(string Original, string Copy);
