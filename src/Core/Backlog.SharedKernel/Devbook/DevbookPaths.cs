namespace Backlog.SharedKernel.Devbook;

/// <summary>
/// The spellings a devbook path comes in — <c>.devbook/domain</c> and the root-level
/// <c>.domain</c> (local ADR 0089 §2), and for the architecture area <c>.devbook/architecture</c>
/// and <c>.devbook/arc42</c> — and the one every comparison of two paths reads them
/// in. Kept in the kernel so the Brain compares paths the way Devbook does without
/// referencing it (local ADR 0092 §8). Pure: nothing here asks the disk.
/// </summary>
public static class DevbookPaths
{
    /// <summary>The folder every section lives under in the devbook layout.</summary>
    public const string DevbookRoot = ".devbook";

    /// <summary>The folder of rendered diagram artifacts another repository may still
    /// keep beside a chapter (local ADR 0091 §3): generated, never authored. Here so
    /// that a technology project skipping it needs no module.</summary>
    public const string RenderedArtifactsDirectory = "_archify";

    private const string DevbookPrefix = DevbookRoot + "/";

    /// <summary>The architecture area's key: the segment every stored key, remark, record
    /// state and sync address carries, whichever folder name the repository has.</summary>
    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-the-architecture-area-is-read-under-either-folder-name</remarks>
    public const string ArchitectureArea = "arc42";

    /// <summary>The folder name devbook gives the architecture area today; a repository
    /// that has not migrated keeps <see cref="ArchitectureArea"/>.</summary>
    public const string ArchitectureFolder = "architecture";

    /// <summary>The areas the devbook layout recognises under
    /// <see cref="DevbookRoot"/>, in the generator's order; <see cref="FolderSpellings"/>
    /// gives the folder names of each. <c>backlog</c> is read
    /// for the root layout's retired folder only, so it is absent here.</summary>
    public static IReadOnlyList<string> FolderNames { get; } = [ArchitectureArea, "domain", "tech", "design", "ai"];

    private static readonly IReadOnlyList<string> ArchitectureSpellings = [ArchitectureFolder, ArchitectureArea];

    /// <summary>The names an area's folder may have under <see cref="DevbookRoot"/>, the one
    /// to read first when a repository holds several.</summary>
    public static IReadOnlyList<string> FolderSpellings(string area) =>
        IsArchitecture(area) ? ArchitectureSpellings : [area];

    /// <summary>The area a folder name stands for: <see cref="ArchitectureArea"/> for either
    /// architecture name, any other name as given.</summary>
    public static string AreaOf(string folderName) => IsArchitecture(folderName) ? ArchitectureArea : folderName;

    /// <summary>Whether two folder names stand for the same area.</summary>
    public static bool SameArea(string? left, string? right) =>
        left is not null && right is not null && string.Equals(AreaOf(left), AreaOf(right), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a folder name, without its dot, is the architecture area's.</summary>
    public static bool IsArchitecture(string? folderName) =>
        string.Equals(folderName, ArchitectureArea, StringComparison.OrdinalIgnoreCase)
        || string.Equals(folderName, ArchitectureFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A path with forward slashes and no leading <c>./</c> or <c>/</c>, but with the
    /// dot of a dot folder kept: <c>./.github\copilot-instructions.md</c> becomes
    /// <c>.github/copilot-instructions.md</c>.
    /// </summary>
    public static string NormalizeKeepingDotFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;

        var forward = path.Trim().Replace('\\', '/');
        while (forward.StartsWith("./", StringComparison.Ordinal)) forward = forward[2..];
        return forward.TrimStart('/');
    }

    /// <summary>
    /// A path in the root layout's spelling: <c>.devbook/architecture/05-building-block-view.md</c> and
    /// <c>.devbook/architecture/05-building-block-view.md</c> become
    /// <c>.arc42/05-building-block-view.md</c>; anything else comes back with forward slashes and no
    /// leading <c>./</c> or <c>/</c>, otherwise unchanged. The spelling stored keys
    /// and the per-area stores already use, so two paths naming the same chapter
    /// compare equal after this whichever layout either came from.
    /// </summary>
    public static string ConventionalPath(string? path)
    {
        var normalized = NormalizeKeepingDotFolder(path);
        if (!normalized.StartsWith(DevbookPrefix, StringComparison.OrdinalIgnoreCase)) return normalized;

        var rest = normalized[DevbookPrefix.Length..];
        var end = rest.IndexOf('/', StringComparison.Ordinal);
        var name = end < 0 ? rest : rest[..end];

        if (string.Equals(name, ArchitectureFolder, StringComparison.OrdinalIgnoreCase)) return "." + ArchitectureArea + rest[name.Length..];

        return FolderNames.Contains(name, StringComparer.OrdinalIgnoreCase) ? "." + rest : normalized;
    }

    /// <summary>
    /// A record's path as its workflow state is keyed: a path under <c>.devbook/architecture/</c>
    /// becomes the same one under <c>.devbook/arc42/</c>, any other path is returned as given. Unlike
    /// <see cref="ConventionalPath"/> it keeps the layout, because the state's id is a digest
    /// of the path and folding the layout would orphan every state already stored.
    /// </summary>
    public static string RecordKeyPath(string path)
    {
        const string folder = DevbookPrefix + ArchitectureFolder;

        ArgumentNullException.ThrowIfNull(path);

        return path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase)
            ? DevbookPrefix + ArchitectureArea + path[folder.Length..]
            : path;
    }
}
