using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Mcp;

/// <summary>
/// Which devbook folder a chapter path names, and where the file sits inside
/// it, from a repository-relative path with the area folder on the front
/// (<c>.devbook/arc42/adr/0093-….md</c>). Prefixes come from the folder settings, an
/// undotted one included; the rules mirror <c>DevbookChapterResolver</c>, which this
/// project may not reference.
/// </summary>
internal static class ChapterPaths
{
    /// <summary>One spelling for a chapter: forward slashes, no anchor, no
    /// leading <c>./</c> or <c>/</c>. The anchor is dropped because a chapter is a
    /// file — a heading inside it is the same file.</summary>
    internal static string Normalize(string? path)
    {
        var forward = (path ?? string.Empty).Replace('\\', '/').Trim();

        var anchor = forward.IndexOf('#', StringComparison.Ordinal);
        if (anchor >= 0) forward = forward[..anchor].Trim();

        while (forward.StartsWith("./", StringComparison.Ordinal)) forward = forward[2..];

        return forward.TrimStart('/');
    }

    /// <summary>
    /// The folder a normalized path belongs to and the path within it, or null
    /// when no configured folder claims it. In order: a folder a section reads, a
    /// review folder (as <see cref="DevbookReviewFolders.Setting"/>), a section's alias
    /// spelling, and last Instructions, whose empty root claims whatever is left.
    /// </summary>
    /// <remarks>Rule: local ADR 0089 §5; aliases come after review folders, or a review
    /// folder called <c>design</c> would read as the design section.</remarks>
    internal static (DevbookFolderSetting Folder, string RelativePath)? Split(
        IReadOnlyList<DevbookFolderSetting> folders,
        string normalizedPath,
        IReadOnlyCollection<string>? reviewFolders = null)
    {
        if (normalizedPath.Length == 0) return null;

        if (MatchSection(folders, normalizedPath, ReadFolders) is { } read) return read;

        foreach (var reviewFolder in reviewFolders ?? [])
        {
            if (ReviewFolderPath.Within(reviewFolder, normalizedPath) is { } within)
            {
                return (DevbookReviewFolders.Setting(reviewFolder), within);
            }
        }

        if (MatchSection(folders, normalizedPath, Prefixes) is { } aliased) return aliased;

        var root = folders.FirstOrDefault(folder => string.IsNullOrWhiteSpace(folder.DefaultRelativePath));

        return root is null ? null : (root, normalizedPath);
    }

    private static (DevbookFolderSetting Folder, string RelativePath)? MatchSection(
        IReadOnlyList<DevbookFolderSetting> folders,
        string normalizedPath,
        Func<DevbookFolderSetting, IEnumerable<string>> prefixesOf)
    {
        foreach (var folder in folders)
        {
            foreach (var prefix in prefixesOf(folder))
            {
                if (!StartsWithSegment(normalizedPath, prefix)) continue;

                return (folder, normalizedPath[(prefix.Length + 1)..]);
            }
        }

        return null;
    }

    /// <summary>The folders a section really reads or keys under, as written: its
    /// configured path when inside the repository, its devbook default, and its
    /// legacy root folder. None of the alias spellings <see cref="Prefixes"/> adds.</summary>
    private static IEnumerable<string> ReadFolders(DevbookFolderSetting folder)
    {
        var seen = new List<string>();

        foreach (var candidate in new[] { folder.EffectivePath, folder.DefaultRelativePath, folder.LegacyRelativePath })
        {
            var normalized = Normalize(candidate).TrimEnd('/');
            if (normalized.Length == 0 || Path.IsPathRooted(normalized)) continue;
            if (!seen.Contains(normalized, StringComparer.OrdinalIgnoreCase)) seen.Add(normalized);
        }

        return seen;
    }

    /// <summary>
    /// Whether a path a folder claims is something this server will open: a Markdown
    /// file under an area folder, or <see cref="DevbookInstructionSources.IsInstructionSource"/>
    /// under Instructions. Containment alone is not enough there: its root is the whole
    /// clone, so <c>.git/config</c> would be contained.
    /// </summary>
    internal static bool IsReadableChapter(DevbookFolderSetting folder, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(folder.DefaultRelativePath))
        {
            return DevbookInstructionSources.IsInstructionSource(relativePath);
        }

        var path = Normalize(relativePath);

        if (path.Length == 0) return false;
        if (!path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return false;

        var segments = path.Split('/');

        return !segments.Any(segment => segment is "." or ".." || segment.Length == 0)
            && !segments.Any(DevbookInstructionSources.IsExcludedName);
    }

    /// <summary>Where a chapter's history file sits in its folder, whether or not it exists;
    /// null for all but a decision record of the architecture section.</summary>
    internal static string? HistoryOf(DevbookFolderSetting folder, string relativePath) =>
        InArchitecture(folder, relativePath) is { } path && DevbookDecisionHistory.HistoryPathOf(path) is { } history
            ? history[ArchitecturePrefix.Length..]
            : null;

    /// <summary>Whether a chapter is a decision's history file in the architecture section.</summary>
    internal static bool IsHistoryFile(DevbookFolderSetting folder, string relativePath) =>
        InArchitecture(folder, relativePath) is { } path && DevbookDecisionHistory.IsHistoryPath(path);

    private const string ArchitecturePrefix = ".arc42/";

    /// <summary>A path of the architecture section as <see cref="DevbookDecisionHistory"/> reads
    /// it, wherever the folder is configured; null for another folder's.</summary>
    private static string? InArchitecture(DevbookFolderSetting folder, string relativePath) =>
        string.Equals(folder.Key + "/", ArchitecturePrefix, StringComparison.OrdinalIgnoreCase)
            ? ArchitecturePrefix + relativePath
            : null;

    /// <summary>
    /// Whether a path relative to the Brain's root is a note this server will
    /// open: any Markdown file, never under a dot-folder (a notes app's own state)
    /// or an excluded folder. Not <see cref="IsReadableChapter"/>, which would read the
    /// Brain's empty path as Instructions. Syntactic only; containment is
    /// <see cref="ResolveWithin"/>'s.
    /// </summary>
    internal static bool IsReadableBrainNote(string relativePath)
    {
        var path = Normalize(relativePath);

        if (path.Length == 0) return false;
        if (!path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return false;

        var segments = path.Split('/');

        // A colon is never part of a note's name: on NTFS it names an alternate
        // data stream of a file (plan.md:x.md), and on a drive-letter path it is
        // a root somewhere else entirely.
        return !segments.Any(segment => segment.Length == 0 || segment.StartsWith('.') || segment.Contains(':'))
            && !segments.Any(DevbookInstructionSources.IsExcludedName);
    }

    /// <summary>The folder names a path may carry: the key, the configured path,
    /// its last segment, and each of those without a leading dot.</summary>
    private static IEnumerable<string> Prefixes(DevbookFolderSetting folder)
    {
        var seen = new List<string>();

        foreach (var candidate in new[] { folder.EffectivePath, folder.Key })
        {
            var normalized = Normalize(candidate).TrimEnd('/');
            if (normalized.Length == 0) continue;

            // A rooted override names somewhere off the clone entirely, so the
            // whole of it is not a prefix any selection carries; its last segment
            // still is, because that is the folder the reader walked.
            if (!Path.IsPathRooted(normalized)) Add(normalized);

            var lastSeparator = normalized.LastIndexOf('/');
            if (lastSeparator >= 0) Add(normalized[(lastSeparator + 1)..]);
        }

        return seen;

        void Add(string prefix)
        {
            AddOne(prefix);
            if (prefix.StartsWith('.')) AddOne(prefix[1..]);
        }

        void AddOne(string prefix)
        {
            if (prefix.Length > 0 && !seen.Contains(prefix, StringComparer.OrdinalIgnoreCase)) seen.Add(prefix);
        }
    }

    private static bool StartsWithSegment(string path, string segment) =>
        path.Length > segment.Length
        && path[segment.Length] == '/'
        && path.StartsWith(segment, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The full path of a relative path under a root, or null when it does not
    /// stay there. The check is on the result, not the input: the path comes over the
    /// wire, and <c>Path.Combine</c> discards the root when the second argument is rooted.
    /// </summary>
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
            return null;
        }
    }
}
