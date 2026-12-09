namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// A repository's evidence source: the ref its published evidence lives on — devbook's
/// <c>publish-evidence</c> procedure pushes the latest default-branch run to the orphan
/// branch <c>evidence/main</c> — read as a branch snapshot, its index on disk and its
/// files fetched only when asked for.
/// <para>
/// The ref holds one folder per run, <c>&lt;short-sha&gt;/</c>, with a journey's run
/// under <c>journeys/</c> at the path its run folder has in the repository. A journey's
/// run is looked up here first, and the chapter's own tree is read only when the ref
/// holds none for it, so a repository that never published keeps reading as it did.
/// </para>
/// </summary>
/// <param name="RepositoryAlias">The repository the evidence belongs to.</param>
/// <param name="Ref">The branch read, <see cref="DefaultRef"/> unless the repository names another.</param>
/// <param name="Commit">The evidence commit the index on disk describes.</param>
/// <param name="RootPath">Where the snapshot's files land on disk.</param>
/// <param name="Files">Every file the commit holds under <paramref name="Prefix"/>,
/// ref-relative and <c>/</c>-separated, whether or not it has been fetched.</param>
/// <param name="Prefix">The folder inside the ref the repository reads its evidence
/// under, or empty for the whole ref; <paramref name="Files"/> holds only what is
/// under it, still at its path in the ref.</param>
public sealed record DevbookEvidence(
    string RepositoryAlias,
    string Ref,
    string Commit,
    string RootPath,
    IReadOnlyList<string> Files,
    string Prefix = "")
{
    /// <summary>The ref a repository's evidence is read from when it names none.</summary>
    public const string DefaultRef = "evidence/main";

    private const string RunFile = "run.json";

    private const string JourneysFolder = "journeys";

    /// <summary>The evidence commit as a source line names it.</summary>
    public string ShortCommit => Commit.Length > 7 ? Commit[..7] : Commit;

    /// <summary>
    /// Where a journey's run sits in the evidence, as a full path on disk — whether or
    /// not its files have been fetched yet — or null when the evidence holds no run for
    /// it.
    /// <para>
    /// <paramref name="runFolder"/> is the run folder's repository-relative path, the
    /// one beside its scenarios file. A published run keeps that path under a
    /// <c>journeys/</c> folder; one that kept only its tail — the scenarios file's stem
    /// and the journey, at least — matches too. The longest match wins, so two journeys
    /// of the same name in two contexts never read each other's run.
    /// </para>
    /// </summary>
    public string? RunFolder(string runFolder)
    {
        ArgumentNullException.ThrowIfNull(runFolder);

        var wanted = Normalize(runFolder);
        if (wanted.Length == 0) return null;

        string? best = null;
        var bestLength = 0;
        foreach (var file in Files)
        {
            var path = Normalize(file);
            if (!path.EndsWith("/" + RunFile, StringComparison.OrdinalIgnoreCase)) continue;

            var folder = path[..^(RunFile.Length + 1)];
            if (Published(folder) is not { } published) continue;

            var matches = string.Equals(published, wanted, StringComparison.OrdinalIgnoreCase)
                || (published.Contains('/', StringComparison.Ordinal)
                    && wanted.EndsWith("/" + published, StringComparison.OrdinalIgnoreCase));
            if (!matches || published.Length <= bestLength) continue;

            best = folder;
            bestLength = published.Length;
        }

        if (best is null) return null;

        // An index path is GitHub's, but a folder that resolves outside the evidence
        // is no run of it all the same.
        var full = Path.GetFullPath(Path.Combine(RootPath, best.Replace('/', Path.DirectorySeparatorChar)));
        return Relative(full) is null ? null : full;
    }

    /// <summary>A full path inside this evidence as the repository-relative,
    /// <c>/</c>-separated path a fetch selects it by; null for one outside it.</summary>
    public string? Relative(string fullPath)
    {
        ArgumentNullException.ThrowIfNull(fullPath);

        try
        {
            var relative = Path.GetRelativePath(RootPath, Path.GetFullPath(fullPath));
            if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                return null;
            }

            return relative.Replace(Path.DirectorySeparatorChar, '/');
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>The run folder's path as published: what follows the first
    /// <c>journeys/</c> folder, or null when the folder is under none.</summary>
    private static string? Published(string folder)
    {
        var segments = folder.Split('/');
        var index = Array.FindIndex(segments, segment => string.Equals(segment, JourneysFolder, StringComparison.OrdinalIgnoreCase));
        return index < 0 || index == segments.Length - 1 ? null : string.Join('/', segments[(index + 1)..]);
    }

    private static string Normalize(string path)
    {
        var forward = path.Trim().Replace('\\', '/');
        while (forward.StartsWith("./", StringComparison.Ordinal)) forward = forward[2..];
        return forward.Trim('/');
    }
}
