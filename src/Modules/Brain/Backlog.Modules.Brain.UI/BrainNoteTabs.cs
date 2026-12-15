using Backlog.Modules.Devbook.Abstractions;

namespace Backlog.Modules.Brain.UI;

/// <summary>
/// Which tab of the Brain lists a note, so a view drawn over a whole tab — People,
/// Meetings — can open a note where the reader would find it: the tab whose folder,
/// merged folder or group holds the note's path most closely, or the collection tab
/// that lists it by name. A tab the mode draws whole is never the answer, since it
/// would show its own view rather than the note.
/// </summary>
internal static class BrainNoteTabs
{
    /// <summary>The <see cref="DevbookTab.Folder"/> of the tab that lists
    /// <paramref name="path"/> (from the Brain's root, with <c>/</c>), or null when
    /// none of <paramref name="tabs"/> does, or only one <paramref name="drawsWhole"/>.
    /// A folder a tab or a group excludes, such as <c>archive/processed</c>, holds
    /// nothing for it.</summary>
    public static string? TabFolderFor(IReadOnlyList<DevbookTab> tabs, string path, Func<DevbookTab, bool> drawsWhole)
    {
        ArgumentNullException.ThrowIfNull(tabs);
        ArgumentNullException.ThrowIfNull(drawsWhole);
        if (string.IsNullOrWhiteSpace(path)) return null;

        var note = path.Replace('\\', '/');
        string? best = null;
        var bestLength = -1;

        foreach (var tab in tabs)
        {
            if (drawsWhole(tab) || tab.Excluded.Any(folder => Under(note, folder))) continue;

            var length = tab.Chapters?.Any(chapter => string.Equals(chapter.Replace('\\', '/'), note, StringComparison.OrdinalIgnoreCase)) == true
                ? int.MaxValue
                : -1;

            IEnumerable<(string Folder, IReadOnlyList<string> Excluded)> folders =
            [
                .. tab.ListsFolder ? [(tab.Folder, (IReadOnlyList<string>)[])] : Array.Empty<(string, IReadOnlyList<string>)>(),
                .. tab.MergedFolders.Select(group => (group.Folder, group.Excluded)),
                .. tab.Groups.Select(group => (group.Folder, group.Excluded)),
            ];
            foreach (var (folder, excluded) in folders)
            {
                if (Under(note, folder) && !excluded.Any(skip => Under(note, skip))) length = Math.Max(length, folder.TrimEnd('/').Length);
            }

            if (length > bestLength)
            {
                best = tab.Folder;
                bestLength = length;
            }
        }

        return best;
    }

    /// <summary>
    /// Opens <paramref name="path"/> on the tab that lists it through
    /// <paramref name="openNote"/>, else outside every tab through
    /// <paramref name="openFile"/>. Tabs that cannot be read now — the folder
    /// taken away, a name the walk may not see — open the note outside every tab
    /// rather than failing the press.
    /// </summary>
    public static async Task OpenAsync(
        Func<Task<IReadOnlyList<DevbookTab>>> tabs,
        string path,
        Func<DevbookTab, bool> drawsWhole,
        Func<string, string, Task>? openNote,
        Func<string, Task>? openFile)
    {
        ArgumentNullException.ThrowIfNull(tabs);

        string? folder;
        try
        {
            folder = TabFolderFor(await tabs(), path, drawsWhole);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            folder = null;
        }

        if (folder is not null && openNote is not null) await openNote(folder, path);
        else if (openFile is not null) await openFile(path);
    }

    private static bool Under(string path, string folder) =>
        folder.Length > 0 && path.StartsWith(folder.Replace('\\', '/').TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
}
