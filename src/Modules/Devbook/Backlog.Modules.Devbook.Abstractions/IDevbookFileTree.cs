namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// The shape of a resolved devbook folder — which directories and files it
/// holds — asked of whoever knows: the disk (<see cref="DevbookDiskFileTree"/>) or a
/// branch's listing, held before any chapter is fetched. Listing only: a file's text is
/// read from the path this tree named, after <see cref="IDevbookFolderSource.PrepareContentAsync"/>.
/// Paths in and out are full paths, as <see cref="Directory"/> gives and takes them.
/// </summary>
public interface IDevbookFileTree
{
    bool DirectoryExists(string fullPath);

    bool FileExists(string fullPath);

    /// <summary>The immediate subdirectories, as full paths, in no particular
    /// order.</summary>
    IEnumerable<string> EnumerateDirectories(string fullPath);

    /// <summary>The files in a directory matching a <c>*</c>/<c>?</c> pattern
    /// such as <c>*.md</c>, as full paths, in no particular order — this level
    /// only, or every level below when <paramref name="recursive"/>.</summary>
    IEnumerable<string> EnumerateFiles(string fullPath, string searchPattern, bool recursive = false);
}

/// <summary>The disk, as an <see cref="IDevbookFileTree"/>. What every local
/// folder answers with, and what every source answered with before a branch
/// could be listed without being fetched.</summary>
public sealed class DevbookDiskFileTree : IDevbookFileTree
{
    public static DevbookDiskFileTree Instance { get; } = new();

    private DevbookDiskFileTree()
    {
    }

    public bool DirectoryExists(string fullPath) => Directory.Exists(fullPath);

    public bool FileExists(string fullPath) => File.Exists(fullPath);

    public IEnumerable<string> EnumerateDirectories(string fullPath) => Directory.EnumerateDirectories(fullPath);

    public IEnumerable<string> EnumerateFiles(string fullPath, string searchPattern, bool recursive = false) =>
        Directory.EnumerateFiles(fullPath, searchPattern, recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly);
}
