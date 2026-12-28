using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// Where a knowledge reference points, said in the terms the pane selects with: a
/// section plus a path. <see cref="From(string?)"/> hands back nothing for a path whose
/// folder is not a section this product reads, so a panel leaves it as text.
/// </summary>
/// <param name="AreaKey">The section holding the target, as the menu names it (<c>domain</c>,
/// <c>arc42</c>, <c>tech</c>, <c>design</c>, <c>backlog</c>), or a review folder's
/// <c>review/&lt;path&gt;</c>.</param>
/// <param name="Path">Repository-relative, forward slashes, area folder at the front.</param>
/// <param name="Anchor">The heading slug the reference named, or
/// <see langword="null"/> for the file as a whole.</param>
public sealed record DevbookChapterLink(string AreaKey, string Path, string? Anchor)
{
    /// <summary>The same file as the Devbook menu spells it: beneath the area's
    /// own folder and without the area prefix, which is what a menu node carries
    /// and what a selection is remembered by. Both layouts' folder prefixes come
    /// off — <c>.domain/</c> and <c>.devbook/domain/</c> — and a review folder's page is
    /// spelled beneath that folder.</summary>
    public string RelativePath =>
        DevbookTabKeys.IsPersonalTabKey(AreaKey) ? Path
        : DevbookTabKeys.TryReviewFolder(AreaKey, out var reviewFolder) ? ReviewFolderPath.Within(reviewFolder, Path) ?? Path
        : DevbookLayout.WithinFolder(Path);

    /// <summary>
    /// Whether this names a view of the C4 model beside the chapters rather than a
    /// chapter. A C4 view is not in the Devbook menu but selected inside the
    /// architecture panel; a caller that cannot follow one renders it as text.
    /// </summary>
    public bool IsC4View => Path.EndsWith(".dsl", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether this names a section's folder as a whole rather than a
    /// file in it — what <see cref="ForFolder"/> builds, and
    /// <see cref="ForBrainNote"/> for a Brain area, its path ending in a separator.
    /// Following it opens the section's tab as pressing it does: with the chapter that
    /// section has open, or for Technology with its views.</summary>
    public bool IsFolder => Anchor is null && Path.EndsWith('/');

    /// <summary>
    /// A section's folder, for a caller that names a folder rather than a chapter
    /// in it — the Devbook tab's adopted folders. Null when the name is not a
    /// section this product reads, so the caller draws it as text.
    /// </summary>
    public static DevbookChapterLink? ForFolder(string? folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName)) return null;

        var name = folderName.Trim().TrimStart('.').TrimEnd('/');
        if (name.Length == 0 || name.Contains('/', StringComparison.Ordinal)) return null;

        var path = $"{DevbookFolderSetting.DevbookRoot}/{name}/";
        return DevbookAreaCatalog.AreaKeyForPath(path) is { } areaKey ? new DevbookChapterLink(areaKey, path, null) : null;
    }

    /// <summary>
    /// A folder of a section by its repository path with a trailing slash: the section's own
    /// (<c>.devbook/tech/</c>), which opens its tab (<see cref="IsFolder"/>), or one the menu has a
    /// row for (<c>.devbook/domain/work/</c>), which opens that row. Null for any other reference.
    /// </summary>
    public static DevbookChapterLink? ForFolderPath(string? reference)
    {
        if (reference?.EndsWith('/') != true || DevbookAreaCatalog.AreaKeyForPath(reference) is not { } areaKey) return null;

        var isSection = DevbookLayout.WithinFolder(reference).Length == 0;
        return new DevbookChapterLink(areaKey, isSection ? reference : reference.TrimEnd('/'), null);
    }

    /// <summary>The path and anchor back together, the way they were authored. What
    /// a C4 view is looked up by: the workspace and the view key are both needed, and
    /// splitting them was only ever for the chapter case.</summary>
    public string Reference => Anchor is null ? Path : $"{Path}#{Anchor}";

    /// <summary>Reads a link out of a reference as it was authored — a metadata
    /// entry, or a code span in prose — and refuses everything that does not name
    /// a chapter in a section.</summary>
    public static DevbookChapterLink? From(string? link) =>
        DevbookReference.Parse(link) is { } reference ? From(reference) : null;

    /// <summary>
    /// The same reading of a reference something has already parsed: the folder must
    /// name a section and the target be a markdown chapter or a C4 model file;
    /// anything else, another <c>.dsl</c> included, resolves to nothing. A decision's history
    /// file is a link to its record, which shows it, with no anchor: the heading is not the
    /// record's.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-search-stays-in-the-repository-on-screen</remarks>
    public static DevbookChapterLink? From(DevbookReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);

        var path = reference.Path.Trim().Replace('\\', '/');
        if (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
        path = path.TrimStart('/');

        if (!IsChapterFile(path) && !IsC4Workspace(path)) return null;
        if (DevbookAreaCatalog.AreaKeyForPath(path) is not { } areaKey) return null;

        return DevbookDecisionHistory.RecordPathOf(path) is { } record
            ? new DevbookChapterLink(areaKey, record, null)
            : new DevbookChapterLink(areaKey, path, reference.Slug);
    }

    /// <summary>
    /// A note of the Brain, addressed the way the Brain's database names it:
    /// relative to the Brain's root, its first segment the area folder
    /// (<c>projects/plan.md#next</c>). Its area key is the Brain's
    /// (<see cref="DevbookTabKeys.PersonalTabKey"/>), and its path is already the one
    /// the Brain's menu selects by, so <see cref="RelativePath"/> leaves it whole.
    /// A note at the Brain's root sits in no area and resolves to nothing. An area
    /// folder alone, with its trailing slash (<c>_inbox/</c>), names the area's tab
    /// (<see cref="IsFolder"/>).
    /// </summary>
    public static DevbookChapterLink? ForBrainNote(string? link)
    {
        if (DevbookReference.Parse(link) is not { } reference) return null;

        var path = reference.Path.Trim().Replace('\\', '/');
        if (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
        path = path.TrimStart('/');

        var separator = path.IndexOf('/');

        // An area as a whole — its folder and a trailing slash, as the Inbox's queue
        // health opens the Brain's inbox area: that area's tab.
        if (separator > 0 && separator == path.Length - 1 && reference.Slug is null)
        {
            return new DevbookChapterLink(DevbookTabKeys.PersonalTabKey(path[..separator]), path, null);
        }

        if (separator <= 0 || !IsChapterFile(path)) return null;

        return new DevbookChapterLink(DevbookTabKeys.PersonalTabKey(path[..separator]), path, reference.Slug);
    }

    /// <summary>A page of the review folder at <paramref name="folder"/>, addressed by its
    /// repository path under that folder's tab (local ADR 0089 §4); null when the reference
    /// names no Markdown file inside it.</summary>
    public static DevbookChapterLink? ForReviewFolder(string? folder, DevbookReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);

        return folder is not null && IsChapterFile(reference.Path) && ReviewFolderPath.Contains(folder, reference.Path)
            ? new DevbookChapterLink(DevbookTabKeys.ReviewTabKey(folder), reference.Path, reference.Slug)
            : null;
    }

    private static bool IsChapterFile(string path) =>
        path.EndsWith(".md", StringComparison.OrdinalIgnoreCase);

    /// <summary>A file of the C4 model, addressed with the view key as its anchor: the
    /// architecture folder's <c>workspace.dsl</c>, a <c>.dsl</c> it includes from
    /// <c>c4/</c>, or a workspace in the <c>_c4/</c> folder that held them before
    /// devbook's contract 33.</summary>
    private static bool IsC4Workspace(string path)
    {
        if (!path.EndsWith(".dsl", StringComparison.OrdinalIgnoreCase)) return false;

        return DevbookPaths.FolderSpellings(DevbookPaths.ArchitectureArea).Any(folder =>
                path.EndsWith($"{folder}/{DevbookC4Paths.WorkspaceFile}", StringComparison.OrdinalIgnoreCase)
                || path.Contains($"{folder}/{DevbookC4Paths.IncludeDirectory}/", StringComparison.OrdinalIgnoreCase))
            || path.Contains($"/{DevbookC4Paths.ReferenceDirectory}/", StringComparison.OrdinalIgnoreCase);
    }
}
