namespace Backlog.Modules.Brain.FileSystem;

/// <summary>
/// An image a Brain note names by a path relative to itself — a book's cover, a
/// session's slide photo — found safely and read for the view: one that leaves the
/// Brain, is not there, or sits behind a link is never one.
/// </summary>
internal static class BrainImageFiles
{
    /// <summary>The file <paramref name="relative"/> names beside the note at
    /// <paramref name="notePath"/>, or null when either leaves the Brain, it is not
    /// there, or it or any folder between it and the Brain's root is a link — a
    /// symbolic link, junction or other reparse point is never followed.</summary>
    public static FileInfo? File(string root, string notePath, string relative)
    {
        if (Path.IsPathRooted(notePath) || Path.IsPathRooted(relative)) return null;

        var fullRoot = Path.GetFullPath(root);
        var note = Path.GetFullPath(Path.Combine([fullRoot, .. Segments(notePath)]));
        if (!Inside(fullRoot, note)) return null;

        return Checked(fullRoot, Path.GetFullPath(Path.Combine([Path.GetDirectoryName(note)!, .. Segments(relative)])));
    }

    /// <summary>The file at <paramref name="relativePath"/> from the Brain's root,
    /// under <see cref="File"/>'s rules.</summary>
    public static FileInfo? FileAt(string root, string relativePath)
    {
        if (Path.IsPathRooted(relativePath)) return null;

        var fullRoot = Path.GetFullPath(root);
        return Checked(fullRoot, Path.GetFullPath(Path.Combine([fullRoot, .. Segments(relativePath)])));
    }

    private static string[] Segments(string path) => path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);

    private static bool Inside(string fullRoot, string full) =>
        full.StartsWith(Path.TrimEndingDirectorySeparator(fullRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary><paramref name="full"/> when it is inside the Brain, there, and
    /// neither it nor a folder between it and the root is a link.</summary>
    private static FileInfo? Checked(string fullRoot, string full)
    {
        if (!Inside(fullRoot, full)) return null;

        var file = new FileInfo(full);
        if (!file.Exists || IsLink(file)) return null;

        var trimmedRoot = Path.TrimEndingDirectorySeparator(fullRoot);
        for (var folder = file.Directory; folder is not null; folder = folder.Parent)
        {
            if (string.Equals(Path.TrimEndingDirectorySeparator(folder.FullName), trimmedRoot, StringComparison.OrdinalIgnoreCase)) return file;
            if (IsLink(folder)) return null;
        }

        return null;
    }

    private static bool IsLink(FileSystemInfo entry) =>
        entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null;

    /// <summary>The media type of an image file the view may show; null for any
    /// other file.</summary>
    public static string? MediaType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".svg" => "image/svg+xml",
        _ => null,
    };

    /// <summary>
    /// <paramref name="file"/> as a <c>data:</c> URI of <paramref name="mediaType"/>,
    /// or null when it is larger than <paramref name="maxBytes"/> — a file that grew
    /// since its length was read included.
    /// </summary>
    public static async Task<string?> ReadDataUriAsync(FileInfo file, string mediaType, long maxBytes, CancellationToken cancellationToken)
    {
        var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 81920, useAsync: true);
        byte[] bytes;
        await using (stream.ConfigureAwait(false))
        {
            if (stream.Length > maxBytes) return null;

            // At most one byte past the cap, so a file that grew since its
            // length was read is refused rather than read whole.
            var buffer = new byte[(int)Math.Min(stream.Length, maxBytes) + 1];
            var total = 0;
            int count;
            while (total < buffer.Length && (count = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken).ConfigureAwait(false)) > 0)
            {
                total += count;
            }

            if (total > maxBytes) return null;
            bytes = buffer[..total];
        }

        return $"data:{mediaType};base64,{Convert.ToBase64String(bytes)}";
    }
}
