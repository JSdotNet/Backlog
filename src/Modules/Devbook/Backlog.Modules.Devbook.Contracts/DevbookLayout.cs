using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Contracts;

/// <summary>
/// The two places a repository can keep its devbook folders — nested under
/// <c>.devbook/</c> with the rollup in <c>.devbook/_meta/</c>, or at the root as
/// <c>.arc42</c>, <c>.domain</c> with <c>_meta/</c> — so a reader comparing a path
/// against a folder accepts both (local ADR 0089 §2). Pure except
/// <see cref="UsesDevbookLayout"/>, which asks the disk and never throws.
/// </summary>
public static class DevbookLayout
{
    /// <summary>The generated rollup's directory, beside the folders it indexes.</summary>
    public const string MetaDirectory = "_meta";

    /// <summary>The folder of rendered diagram artifacts another repository may still
    /// keep beside a chapter (local ADR 0091 §3): generated, never authored.</summary>
    public const string RenderedArtifactsDirectory = DevbookPaths.RenderedArtifactsDirectory;

    /// <summary>
    /// A path in the root layout's spelling: <c>.devbook/architecture/05-building-block-view.md</c> and
    /// <c>.devbook/architecture/05-building-block-view.md</c> become
    /// <c>.arc42/05-building-block-view.md</c>; anything else comes back with forward slashes and no
    /// leading <c>./</c> or <c>/</c>, otherwise unchanged. The spelling stored keys
    /// and the per-area stores already use, so two paths naming the same chapter
    /// compare equal after this whichever layout either came from. The rule itself
    /// is the kernel's (<see cref="DevbookPaths.ConventionalPath"/>), so a context
    /// beside Devbook reads a path the same way.
    /// </summary>
    public static string ConventionalPath(string? path) => DevbookPaths.ConventionalPath(path);

    /// <summary>
    /// A repository-relative path relative to the devbook folder it is in:
    /// <c>inbox/domain.md</c> for both <c>.domain/inbox/domain.md</c> and
    /// <c>.devbook/domain/inbox/domain.md</c>. A path with no folder segment comes
    /// back as it is.
    /// </summary>
    public static string WithinFolder(string? path)
    {
        var conventional = ConventionalPath(path);
        var separator = conventional.IndexOf('/');
        return separator >= 0 ? conventional[(separator + 1)..] : conventional;
    }

    /// <summary>
    /// Whether <paramref name="path"/> is <paramref name="folder"/> itself or lies
    /// under it, comparing both in the conventional spelling — so a
    /// <c>.devbook/tech/…</c> row is in the <c>.tech</c> scope and a
    /// <c>.tech/…</c> row in the <c>.devbook/tech</c> one.
    /// </summary>
    public static bool IsInFolder(string? path, string? folder)
    {
        var conventionalFolder = ConventionalPath(folder).TrimEnd('/');
        if (conventionalFolder.Length == 0) return false;

        var conventional = ConventionalPath(path);
        return string.Equals(conventional, conventionalFolder, StringComparison.OrdinalIgnoreCase)
            || DevbookChapterKey.StartsWithSegment(conventional, conventionalFolder);
    }

    /// <summary>
    /// Whether the repository at <paramref name="repositoryRoot"/> keeps any of its
    /// devbook folders under <c>.devbook/</c>. A <c>.devbook/</c> holding only
    /// configuration does not count: that is a repository wired for the devbook
    /// tooling whose chapters have not moved yet.
    /// </summary>
    public static bool UsesDevbookLayout(string? repositoryRoot)
    {
        if (string.IsNullOrWhiteSpace(repositoryRoot)) return false;

        try
        {
            return DevbookPaths.FolderNames.SelectMany(DevbookPaths.FolderSpellings).Any(name =>
                Directory.Exists(System.IO.Path.Combine(repositoryRoot, DevbookFolderSetting.DevbookRoot, name)));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The repository-wide rollup directory for a layout:
    /// <c>.devbook/_meta</c> or <c>_meta</c>.</summary>
    public static string MetaDirectoryFor(string repositoryRoot, bool devbookLayout) =>
        devbookLayout
            ? System.IO.Path.Combine(repositoryRoot, DevbookFolderSetting.DevbookRoot, MetaDirectory)
            : System.IO.Path.Combine(repositoryRoot, MetaDirectory);
}
