namespace Backlog.Channel.Mcp;

/// <summary>
/// The git folder a checkout shares with its clone, read from git's own files, so a call that
/// asks starts no process. Two checkouts belong to one clone when theirs is the same.
/// </summary>
internal static class GitCommonFolder
{
    private const string Pointer = "gitdir: ";

    private static StringComparison Comparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    /// The shared git folder of the checkout whose root is <paramref name="checkout"/>: its
    /// <c>.git</c> folder, or, for a linked worktree, the clone's. Null for any other folder, one
    /// inside a checkout included, and for one that cannot be read or is not on a local path.
    /// </summary>
    /// <remarks>A worktree counts only when the clone's own <c>worktrees</c> folder records it back:
    /// anyone can write a <c>.git</c> file that points at another clone, and this decides what a grant reads.</remarks>
    public static string? Of(string? checkout)
    {
        if (string.IsNullOrWhiteSpace(checkout) || !IsLocal(checkout)) return null;

        try
        {
            var own = Path.Combine(Path.GetFullPath(checkout), ".git");
            if (Directory.Exists(own)) return own;
            if (FirstLine(own) is not { } line || !line.StartsWith(Pointer, StringComparison.Ordinal)) return null;

            var linked = Path.GetFullPath(line[Pointer.Length..].Trim(), Path.GetDirectoryName(own)!);
            if (!IsLocal(linked)) return null;

            return FirstLine(Path.Combine(linked, "gitdir")) is { Length: > 0 } back
                   && Same(Path.GetFullPath(back, linked), own)
                   && FirstLine(Path.Combine(linked, "commondir")) is { Length: > 0 } pointed
                   && Path.GetFullPath(pointed, linked) is var common
                   && Same(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(linked)), Path.Combine(common, "worktrees"))
                ? common
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Whether both name one folder, compared as the file system compares; false for null.</summary>
    public static bool Same(string? one, string? other) =>
        one is not null
        && other is not null
        && string.Equals(Path.TrimEndingDirectorySeparator(one), Path.TrimEndingDirectorySeparator(other), Comparison);

    // A network path can hang on a machine that is not there.
    private static bool IsLocal(string path) =>
        Path.IsPathFullyQualified(path)
        && !path.StartsWith(@"\\", StringComparison.Ordinal)
        && !path.StartsWith("//", StringComparison.Ordinal);

    private static string? FirstLine(string file) =>
        File.Exists(file) ? File.ReadLines(file).FirstOrDefault()?.Trim() : null;
}
