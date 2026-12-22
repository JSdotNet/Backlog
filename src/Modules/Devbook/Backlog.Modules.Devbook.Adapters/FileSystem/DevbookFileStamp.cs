using System.Globalization;
using System.Text;

namespace Backlog.Modules.Devbook.Adapters.FileSystem;

/// <summary>
/// A file's size and last write time: what <see cref="DevbookFileCache{T}"/> and a kept
/// reading compare to tell that a file moved.
/// </summary>
public static class DevbookFileStamp
{
    /// <summary>The stamp of <paramref name="path"/>; null when it does not exist or cannot be stamped.</summary>
    public static (long Length, long WriteTicks)? Of(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? (file.Length, file.LastWriteTimeUtc.Ticks) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// One line per path with its stamp, <c>-</c> for one that is absent or unstampable — so
    /// a file appearing, going or moving changes the text.
    /// </summary>
    public static string Of(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var text = new StringBuilder();
        foreach (var path in paths)
        {
            text.Append(path).Append('|');
            text.Append(Of(path) is { } stamp ? string.Create(CultureInfo.InvariantCulture, $"{stamp.Length}|{stamp.WriteTicks}") : "-");
            text.Append('\n');
        }

        return text.ToString();
    }
}
