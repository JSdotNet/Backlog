namespace Backlog.SharedKernel.Storage;

/// <summary>
/// Paths on this machine as its file system reads them: compared by its own rule for case, and
/// followed through every link to where a file really is — so a check that a file sits inside a
/// folder judges the file it would open, not the way the path is spelled.
/// </summary>
public static class LocalPaths
{
    /// <summary>The most links one path is followed through before it is taken as a loop — the
    /// limit a POSIX system puts on a path's symbolic links.</summary>
    internal const int MaxLinkHops = 40;

    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    /// <summary>How two paths compare here: without regard to case on Windows and macOS, whose
    /// file systems ignore it, and exactly elsewhere.</summary>
    public static StringComparison Comparison { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The comparer for <see cref="Comparison"/>, for a set or a dictionary of paths.</summary>
    public static StringComparer Comparer { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>
    /// Where <paramref name="path"/> really is: fully qualified, with every link on the way — a
    /// folder or the file itself, a junction or a symbolic link, absolute or relative, one leading
    /// to another — followed to what it leads to. Only links are followed
    /// (<see cref="FileSystemInfo.LinkTarget"/>), so a placeholder that is no link, such as a
    /// OneDrive file not yet downloaded, stays where it is.
    /// <para>
    /// Null when there is no answer to trust: a path that is not fully qualified, one that does
    /// not exist, a loop or a chain past <see cref="MaxLinkHops"/>, a folder that cannot be
    /// read, and a path on a network share or a link that leads to one — a UNC path, or a drive
    /// Windows maps to a share. Neither is looked at, since looking would hand the share this
    /// machine's credentials.
    /// </para>
    /// </summary>
    public static string? RealPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || IsNetwork(path)) return null;

        try
        {
            var current = Path.GetFullPath(path);
            var root = Path.GetPathRoot(current)!;
            var remaining = new Queue<string>(current[root.Length..].Split(Separators, StringSplitOptions.RemoveEmptyEntries));
            var reached = root;
            var hops = 0;

            while (remaining.TryDequeue(out var part))
            {
                var candidate = Path.Combine(reached, part);
                var target = LinkTargetOf(candidate);

                if (target is null)
                {
                    reached = candidate;
                    continue;
                }

                if (++hops > MaxLinkHops || IsNetwork(target)) return null;

                // A relative target leads from the folder the link sits in.
                var resolved = Path.GetFullPath(target, reached);
                if (IsNetwork(resolved)) return null;

                // Walk the target from its root, then whatever followed the link.
                var resolvedRoot = Path.GetPathRoot(resolved)!;
                remaining = new Queue<string>(resolved[resolvedRoot.Length..]
                    .Split(Separators, StringSplitOptions.RemoveEmptyEntries)
                    .Concat(remaining));
                reached = resolvedRoot;
            }

            return File.Exists(reached) || Directory.Exists(reached) ? reached : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>What the link at <paramref name="path"/> names, as written; null when it is no
    /// link. Read off the link itself, file or folder alike: asking whether the path is a folder
    /// would follow the link to its target first. Throws when it is not there or cannot be read
    /// — <see cref="FileSystemInfo.LinkTarget"/> alone answers null for that, which would pass an
    /// unreadable link off as none.</summary>
    private static string? LinkTargetOf(string path)
    {
        var info = new FileInfo(path);

        return info.ResolveLinkTarget(returnFinalTarget: false) is null ? null : info.LinkTarget;
    }

    /// <summary>Whether <paramref name="path"/> may name a network share, on Windows: one that
    /// opens with two separators — <c>\\server\share</c>, <c>\\?\UNC\server\share</c>, or any other
    /// device path but one to a drive, such as <c>\\?\C:\</c> — and one on a drive Windows reports
    /// as a network drive: a mapped share, or a <c>subst</c> over one. A drive whose kind cannot
    /// be read counts as a network drive. Asking the kind of a drive reaches no share.</summary>
    private static bool IsNetwork(string path)
    {
        if (!OperatingSystem.IsWindows()) return false;

        string drive;
        if (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':')
        {
            drive = path[..2];
        }
        else if (path.Length >= 2 && IsSeparator(path[0]) && IsSeparator(path[1]))
        {
            var toDrive = path.Length >= 6 && path[2] is '?' or '.' && IsSeparator(path[3]) && char.IsAsciiLetter(path[4]) && path[5] == ':';
            if (!toDrive) return true;
            drive = path[4..6];
        }
        else
        {
            return false;
        }

        try
        {
            return new DriveInfo(drive).DriveType is DriveType.Network;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static bool IsSeparator(char c) => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;
}
