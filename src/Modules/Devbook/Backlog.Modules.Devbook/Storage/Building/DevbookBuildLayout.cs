using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Storage.Building;

/// <summary>
/// Which folders of a repository the builder indexes and how a path names its
/// folder — the two things that differ between the devbook layout (what
/// <c>DevbookBuilderParityTests</c> compares) and the root layout (<c>.arc42</c>, … at
/// the root, same rules). The outline is derived by <see cref="DevbookOutlineBuilder"/>
/// (local ADR 0089 §2).
/// <para>A <see cref="DevbookCorpusProfile"/> may name its own folders, in order, the first
/// containing a path being its folder; with no folder conventions none applies to
/// them, even one called <c>design</c> (<see cref="ConventionFolderForPath"/>).</para>
/// </summary>
internal sealed record DevbookBuildLayout(
    bool IsDevbookLayout,
    IReadOnlyList<string> Folders)
{
    /// <summary>The repository-wide scope.</summary>
    public const string RepositoryScope = ".";

    private static readonly string[] DevbookFolderNames = [.. DevbookPaths.FolderNames.SelectMany(DevbookPaths.FolderSpellings)];

    private static readonly string[] RootFolderNames = [$".{DevbookPaths.ArchitectureArea}", ".domain", ".backlog", ".tech", ".design", ".ai"];

    /// <summary>The profile the folder is read under; a repository's unless a
    /// profile's own discovery made this layout.</summary>
    public DevbookCorpusProfile Profile { get; private init; } = DevbookCorpusProfile.Repository;

    /// <summary>
    /// The layout of <paramref name="repositoryRoot"/> and the folders it actually
    /// has, in the generator's fixed order, one per area: a repository holding both
    /// architecture folders is read from the first of <see cref="DevbookPaths.FolderSpellings"/>.
    /// No folders at all is an ordinary answer: there is nothing to build.
    /// </summary>
    public static DevbookBuildLayout Discover(string repositoryRoot)
    {
        if (DevbookLayout.UsesDevbookLayout(repositoryRoot))
        {
            var folders = DevbookPaths.FolderNames
                .Select(area => DevbookPaths.FolderSpellings(area)
                    .Select(name => $"{DevbookFolderSetting.DevbookRoot}/{name}")
                    .FirstOrDefault(folder => Directory.Exists(Path.Combine(repositoryRoot, folder))))
                .OfType<string>()
                .ToArray();

            return new DevbookBuildLayout(true, folders);
        }

        var rootFolders = RootFolderNames
            .Where(folder => Directory.Exists(Path.Combine(repositoryRoot, folder)))
            .ToArray();

        return new DevbookBuildLayout(false, rootFolders);
    }

    /// <summary>
    /// The layout of a folder read under <paramref name="profile"/>: the folders
    /// the profile names, in its order — which, through <see cref="Folders"/>, are
    /// also what a tagged inputs fingerprint records, so a new folder makes the
    /// database stale — or, where it names none, the repository layout's own
    /// discovery read under the profile.
    /// </summary>
    public static DevbookBuildLayout Discover(string root, DevbookCorpusProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return profile.Folders(root) is { } folders
            ? new DevbookBuildLayout(false, folders) { Profile = profile }
            : Discover(root) with { Profile = profile };
    }

    /// <summary>The name of the architecture folder this layout indexes under <c>.devbook/</c>,
    /// or <see langword="null"/> when it has none there.</summary>
    public string? ArchitectureFolder =>
        IsDevbookLayout ? Folders.Select(folder => folder[(folder.LastIndexOf('/') + 1)..]).FirstOrDefault(DevbookPaths.IsArchitecture) : null;

    /// <summary>The scopes: the repository, then each folder.</summary>
    public IReadOnlyList<string> Scopes => Folders.Count == 0 ? [] : [RepositoryScope, .. Folders];

    /// <summary>
    /// The folder a repository-relative path belongs to, as the generator's
    /// <c>folderKindForPath</c> names it — <c>domain</c> for
    /// <c>.devbook/domain/…</c>, a profile's own folder for its <c>projects/…</c>
    /// — or <see langword="null"/> outside every folder.
    /// </summary>
    public string? FolderKindForPath(string relativePath)
    {
        var normalized = relativePath.Replace('\\', '/');

        if (!Profile.HasFolderConventions)
        {
            return Folders.FirstOrDefault(folder => normalized.StartsWith(folder + "/", StringComparison.Ordinal));
        }

        if (IsDevbookLayout)
        {
            const string prefix = DevbookFolderSetting.DevbookRoot + "/";
            if (!normalized.StartsWith(prefix, StringComparison.Ordinal)) return null;
            var subject = normalized[prefix.Length..];
            return DevbookFolderNames.FirstOrDefault(name => subject.StartsWith(name + "/", StringComparison.Ordinal));
        }

        return RootFolderNames.FirstOrDefault(name => normalized.StartsWith(name + "/", StringComparison.Ordinal)) is { } folder
            ? folder[1..]
            : null;
    }

    /// <summary>
    /// The devbook folder whose conventions apply to a path — its reading-order
    /// slots and its <c>kind</c> fallback. The path's folder in a
    /// repository; nothing under a profile without folder conventions, whose
    /// folders carry none of them.
    /// </summary>
    public string? ConventionFolderForPath(string relativePath) =>
        Profile.HasFolderConventions ? FolderKindForPath(relativePath) : null;

    /// <summary>
    /// The chapter's <c>type</c>, falling back to <c>kind</c> in <c>tech</c>, where
    /// the field had that name before.
    /// </summary>
    public static object? ResolveType(string? folder, IReadOnlyDictionary<string, object?>? meta)
    {
        if (meta is null) return null;
        if (meta.TryGetValue("type", out var type) && type is not null && !(type is string { Length: 0 })) return type;
        if (folder != "tech") return null;
        return meta.TryGetValue("kind", out var legacy) && legacy is not null && !(legacy is string { Length: 0 }) ? legacy : null;
    }
}
