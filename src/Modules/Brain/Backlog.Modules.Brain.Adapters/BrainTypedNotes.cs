using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// Where the views over one note <c>type</c> — the Books shelf, the Meetings view —
/// look for their notes (local ADR 0076 §3): every note the Brain's database knows
/// as that type, every note in the collection's own top folder, and every note in
/// the folders the view writes into, so a note just written shows before the
/// database is rebuilt. A path in a dot-folder is never one. Each caller reads the
/// candidates from disk, keeps those whose own block names the type, and applies
/// its own rule for the ignored folders.
/// </summary>
internal static class BrainTypedNotes
{
    /// <summary>The notes the database at the Brain's root knows as
    /// <paramref name="noteType"/>, by path from the root with <c>/</c>.</summary>
    public static IEnumerable<string> Indexed(string root, string noteType) =>
        BrainFolderSource.NoteTypesAt(BrainDatabaseLocation.ForBrainFolder(root))
            .Where(row => BrainConventions.HasType(row.Kind, noteType))
            .Select(row => row.Path);

    /// <summary>
    /// The candidate paths, from the root with <c>/</c>, each once: <paramref name="indexed"/>,
    /// then every <c>.md</c> under the folder each collection of
    /// <paramref name="noteType"/> lists and under <paramref name="writtenInto"/>.
    /// A folder that is not there, or is taken away mid-walk, adds nothing.
    /// </summary>
    public static IReadOnlyCollection<string> Candidates(
        string root,
        BrainLayout layout,
        string noteType,
        IEnumerable<string> indexed,
        IEnumerable<string> writtenInto,
        CancellationToken cancellationToken)
    {
        var candidates = new HashSet<string>(indexed.Select(path => path.Replace('\\', '/')), StringComparer.OrdinalIgnoreCase);

        var folders = layout.Collections
            .Where(collection => string.Equals(collection.Collection.Type, noteType, StringComparison.OrdinalIgnoreCase) && collection.Folder is not null)
            .Select(collection => collection.Folder!)
            .Concat(writtenInto);

        foreach (var folder in folders)
        {
            var full = Path.Combine([root, .. folder.Split('/')]);
            if (!Directory.Exists(full)) continue;

            try
            {
                foreach (var file in Directory.EnumerateFiles(full, "*.md", SearchOption.AllDirectories))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    candidates.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A folder taken away mid-walk is read on the next change.
            }
        }

        candidates.RemoveWhere(path => path.Split('/').Any(segment => segment.StartsWith('.')));
        return candidates;
    }

    /// <summary>Whether <paramref name="path"/> is below <paramref name="folder"/>,
    /// both from the Brain's root.</summary>
    public static bool Under(string path, string folder) =>
        path.StartsWith(folder.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
}
