namespace Backlog.UI.Components.Layout;

/// <summary>What a row in a folder is. Folders may hold more of these; files may
/// not, and a caller that gives a file children is describing something this
/// component has no way to draw.</summary>
public enum FolderEntryKind
{
    Folder,
    File
}

/// <summary>
/// One thing inside a folder, as <see cref="FolderView"/> needs to know it. A caller maps
/// its own richer type onto this, as with <see cref="Menus.TreeNode"/>, and finds the
/// original again by <see cref="Path"/>.
/// </summary>
/// <param name="Path">Unique within one <see cref="FolderView"/>, and what a selection
/// reports. Usually the path relative to the folder's root.</param>
/// <param name="Name">What the row shows.</param>
/// <param name="Children">What is inside, for a folder. Null and empty mean the
/// same to the view; a caller that has not looked yet says so with
/// <paramref name="Message"/>.</param>
/// <param name="SizeInBytes">Shown beside a file's name; null when the caller
/// does not know it, never a fabricated zero.</param>
/// <param name="Available">False for something that is there but cannot be
/// opened; the row still shows, disabled.</param>
/// <param name="Message">Why it is unavailable, or anything else worth saying on
/// hover.</param>
public sealed record FolderEntry(
    string Path,
    string Name,
    FolderEntryKind Kind = FolderEntryKind.File,
    IReadOnlyList<FolderEntry>? Children = null,
    long? SizeInBytes = null,
    bool Available = true,
    string? Message = null)
{
    /// <summary>What is inside, never null — so a caller can walk without asking
    /// first.</summary>
    public IReadOnlyList<FolderEntry> Items => Children ?? [];

    public bool IsFolder => Kind is FolderEntryKind.Folder;

    /// <summary>A folder, with what is in it.</summary>
    public static FolderEntry Folder(string path, string name, params FolderEntry[] children) =>
        new(path, name, FolderEntryKind.Folder, children);

    /// <summary>A file.</summary>
    public static FolderEntry File(string path, string name, long? sizeInBytes = null) =>
        new(path, name, FolderEntryKind.File, null, sizeInBytes);

    /// <summary>Everything under this entry, including itself, depth first — the
    /// order it is written on screen.</summary>
    public IEnumerable<FolderEntry> Flatten()
    {
        yield return this;

        foreach (var descendant in Items.SelectMany(child => child.Flatten()))
        {
            yield return descendant;
        }
    }
}
