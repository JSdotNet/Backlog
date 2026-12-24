namespace Backlog.Modules.DevPc.Cli.Disk;

/// <summary>Finds the Git repository a path is in, from its files alone: it starts no process.</summary>
internal static class GitFolder
{
    private const string Pointer = "gitdir:";

    /// <summary>The main folder of the repository <paramref name="path"/> is in, a linked worktree's too. A path that is
    /// gone is looked up from the nearest folder that is left; null when there is no repository around it, when it is
    /// not on a drive of this PC, or when it cannot be read. The person's home folder is never the answer: one kept in Git
    /// for its settings says nothing about what is below it.</summary>
    public static string? RepositoryOf(string path) =>
        RepositoryOf(path, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <inheritdoc cref="RepositoryOf(string)"/>
    /// <param name="path">The folder or file to look up.</param>
    /// <param name="home">The person's home folder.</param>
    internal static string? RepositoryOf(string path, string home)
    {
        // A network or WSL path can hang on a machine that is not there.
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal)) return null;

        try
        {
            if (OperatingSystem.IsWindows() && new DriveInfo(path).DriveType is DriveType.Network) return null;

            for (var folder = new DirectoryInfo(Path.GetFullPath(path)); folder is not null; folder = folder.Parent)
            {
                if (string.Equals(folder.FullName, home, StringComparison.OrdinalIgnoreCase)) return null;

                var git = Path.Combine(folder.FullName, ".git");
                if (Directory.Exists(git)) return Path.TrimEndingDirectorySeparator(folder.FullName);
                if (File.Exists(git)) return MainFolder(folder.FullName, File.ReadAllText(git));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }

        return null;
    }

    /// <summary>The main folder a worktree's <c>.git</c> file points into; a submodule's file points elsewhere and is its own.</summary>
    private static string MainFolder(string folder, string pointer)
    {
        var line = pointer.Split('\n')[0].Trim();
        if (line.StartsWith(Pointer, StringComparison.Ordinal))
        {
            var target = Path.GetFullPath(line[Pointer.Length..].Trim(), folder);
            var worktrees = Path.GetDirectoryName(target);
            var git = Path.GetDirectoryName(worktrees);
            if (Path.GetFileName(worktrees) == "worktrees" && Path.GetFileName(git) == ".git" && Path.GetDirectoryName(git) is { Length: > 0 } main) return main;
        }

        return Path.TrimEndingDirectorySeparator(folder);
    }
}
