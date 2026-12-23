using Backlog.Modules.Devbook.Abstractions;

using Backlog.Modules.Devbook.Chapters;
using Backlog.SharedKernel.Devbook;
namespace Backlog.Modules.Devbook.Adapters.FileSystem.Chapters;

/// <summary>
/// Turns "this area, this folder, that selection" into the one chapter file an
/// editor may write — or into nothing at all.
/// <para>
/// Every failing step answers null rather than throwing, so the surface renders with
/// <c>CanEdit="false"</c> instead of an Edit button that throws. A selection may carry
/// its area prefix or not; <see cref="DevbookPath.Matches"/> treats both as one.
/// </para>
/// </summary>
public static class DevbookChapterResolver
{
    /// <summary>Resolves against a folder the devbook-folder port has already
    /// located; an unavailable folder resolves to null, its reason being the panel's to show.
    /// The location's configured path decides how selections are spelled; without one the
    /// area's conventional folder is read.</summary>
    public static DevbookChapterRef? TryResolve(string areaKey, DevbookFolderLocation? location, string? selection) =>
        location is { Available: true }
            ? TryResolve(areaKey, location.FullPath, selection, location.Folder?.EffectivePath, location.CanEdit)
            : null;

    /// <summary>Resolves against a root a store already holds — the technology
    /// view's location, the design model's folder, the arc42 folder. Same rules.
    /// <paramref name="folderPath"/> is that root's configured path; omitted, the area's
    /// conventional folder is read.</summary>
    /// <param name="canEdit">Whether the resolved chapter may be written to. An unwritable
    /// chapter still resolves, so the surface opens read-only rather than hiding the content.</param>
    public static DevbookChapterRef? TryResolve(
        string areaKey,
        string? rootPath,
        string? selection,
        string? folderPath = null,
        bool canEdit = true)
    {
        if (string.IsNullOrWhiteSpace(areaKey) || string.IsNullOrWhiteSpace(rootPath) || string.IsNullOrWhiteSpace(selection))
        {
            return null;
        }

        var area = NormalizeAreaKey(areaKey);

        foreach (var candidate in Candidates(area, folderPath, selection))
        {
            if (DevbookChapterPaths.ResolveWithin(rootPath, candidate) is not { } fullPath) continue;
            if (!File.Exists(fullPath)) continue;

            return new DevbookChapterRef(area, rootPath, candidate, canEdit);
        }

        return null;
    }

    /// <summary>
    /// The relative paths worth trying, best first.
    /// <para>
    /// A dotted prefix (<c>.arc42/08-x.md</c>) tries the stripped form first; an undotted
    /// one (<c>arc42/08-x.md</c>, <c>docs/arch/08-x.md</c>) could be a real subfolder, so the
    /// literal reading goes first. Existence decides last. Only the first, most specific
    /// prefix (<see cref="FolderPrefixes"/>) is read.
    /// </para>
    /// </summary>
    private static IEnumerable<string> Candidates(string areaKey, string? folderPath, string selection)
    {
        var normalized = DevbookChapterPaths.Normalize(selection);
        if (normalized.Length == 0) yield break;

        var prefixes = FolderPrefixes(areaKey, folderPath);
        if (prefixes.Count == 0)
        {
            // No folder to strip means Instructions: its root is the repository
            // root and its relative paths keep their leading dot (.github/,
            // .claude/). Its configured path is empty and cannot be overridden,
            // so it reaches here whatever the settings say.
            yield return normalized;

            // The menu presents .agents as ".agent" so the three instruction
            // roots read alike, so a selection can name a folder the repository
            // spells differently. Same fallback the instructions panel already
            // makes when it reads the selected file.
            if (normalized.StartsWith(".agent/", StringComparison.OrdinalIgnoreCase))
            {
                yield return ".agents/" + normalized[".agent/".Length..];
            }

            yield break;
        }

        foreach (var prefix in prefixes)
        {
            if (!StartsWithSegment(normalized, prefix)) continue;

            var stripped = normalized[(prefix.Length + 1)..];
            if (prefix[0] == '.')
            {
                yield return stripped;
                yield return normalized;
            }
            else
            {
                yield return normalized;
                yield return stripped;
            }

            yield break;
        }

        yield return normalized;
    }

    /// <summary>The folder names a selection may carry for this area, most
    /// specific first, or nothing at all for an area whose root is the repository
    /// itself. Shared with the chapter key rather than repeated here: the two ask
    /// the same question — which folder is this path spelled against? — and a
    /// second copy of the answer is how a remark and the chapter it is about came
    /// to disagree in the first place.</summary>
    private static IReadOnlyList<string> FolderPrefixes(string areaKey, string? folderPath) =>
        DevbookChapterKey.FolderPrefixes(areaKey, folderPath);

    /// <summary>Whether a selection lies under a folder rather than merely
    /// starting with the same letters. Shared with the chapter key for the reason
    /// the prefix list is: the two are reading one prefix list and must read it
    /// the same way.</summary>
    private static bool StartsWithSegment(string path, string segment) =>
        DevbookChapterKey.StartsWithSegment(path, segment);

    /// <summary>Areas are named without the dot everywhere the menu and the area
    /// catalog speak, but a caller holding a configured folder key (<c>.arc42</c>)
    /// is naming the same area and should not have to translate first.</summary>
    private static string NormalizeAreaKey(string areaKey) => DevbookChapterKey.NormalizeAreaKey(areaKey);
}

/// <summary>
/// The path rules the resolver and the writer share: how a selection is spelled,
/// and what "inside the root" means. Shared so the containment check cannot drift
/// between the resolver's offer and the writer's refusal.
/// </summary>
internal static class DevbookChapterPaths
{
    /// <summary>One spelling for a selection: forward slashes, no anchor, no
    /// leading <c>./</c> or <c>/</c>. Shared with <see cref="DevbookChapterKey"/>,
    /// which needs the same spelling before it can name an area — a selection and
    /// the remark left on it have to normalize alike, or they are two different
    /// chapters.</summary>
    internal static string Normalize(string path) => DevbookChapterKey.Normalize(path);

    /// <summary>
    /// The full path of a repository-relative <c>.devbook/…</c> path, or null for any
    /// other path and for one whose <c>..</c> leads out of the <c>.devbook/</c> folder:
    /// a demo field names a devbook page's demo, never another file of the repository.
    /// </summary>
    internal static string? ResolveUnderDevbook(string? repositoryRoot, string path)
    {
        const string prefix = DevbookPaths.DevbookRoot + "/";

        if (string.IsNullOrWhiteSpace(repositoryRoot)) return null;

        var relative = DevbookPaths.NormalizeKeepingDotFolder(path);
        return relative.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? ResolveWithin(Path.Combine(repositoryRoot, DevbookPaths.DevbookRoot), relative[prefix.Length..])
            : null;
    }

    /// <summary><see cref="ResolveUnderDevbook"/>'s file when it is on disk, else null.</summary>
    internal static string? ExistingUnderDevbook(string? repositoryRoot, string path) =>
        ResolveUnderDevbook(repositoryRoot, path) is { } fullPath && File.Exists(fullPath) ? fullPath : null;

    /// <summary>The full path of a relative path under a root, or null when it
    /// does not stay there. A rooted relative path is the case that makes this
    /// worth having: <c>Path.Combine</c> hands back the absolute path and
    /// discards the root entirely, so the check has to be on the result rather
    /// than on the input.</summary>
    internal static string? ResolveWithin(string rootPath, string relativePath)
    {
        try
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
            var fullPath = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));

            return fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                ? fullPath
                : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // An unusable path is the same answer as one outside the root: there
            // is no chapter here to edit.
            return null;
        }
    }
}
