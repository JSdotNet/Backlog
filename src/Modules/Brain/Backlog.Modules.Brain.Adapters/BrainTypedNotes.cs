using System.Text;

using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// Where the views over one note <c>type</c> — the Books shelf, the Meetings view —
/// look for their notes (local ADR 0076 §3): every note the Brain's database knows
/// as that type, every note in the collection's own top folder, and every note in
/// the folders the view writes into, so a note just written shows before the
/// database is rebuilt. A path in a dot-folder is never one. Each caller reads the
/// candidates from disk, keeps those whose own block names the type, and applies
/// its own rule for the ignored folders — or hands that to <see cref="Read{T}"/>,
/// which also walks the deeper ignored folders so <b>Show hidden</b> can bring their
/// notes back whatever the database holds. <see cref="WriteNewAsync"/> is the one
/// way such a view writes a new note.
/// </summary>
internal static class BrainTypedNotes
{
    /// <summary>The notes the database at the Brain's root knows as
    /// <paramref name="noteType"/>, by path from the root with <c>/</c>.</summary>
    public static IEnumerable<string> Indexed(string root, string noteType) =>
        IndexedAt(BrainDatabaseLocation.ForBrainFolder(root), noteType);

    /// <summary>The notes the database at <paramref name="databasePath"/> knows as
    /// <paramref name="noteType"/>; none while there is none or it will not answer.</summary>
    public static IEnumerable<string> IndexedAt(string? databasePath, string noteType) =>
        BrainFolderSource.NoteTypesAt(databasePath)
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

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// The Brain as a typed-note view reads it: its root, the top folders it
    /// ignores, its layout, its areas and its lens folders. Null while no Brain is
    /// set, its folder is missing, or its conventions cannot be read now.
    /// </summary>
    public static BrainNoteScan? Scan(BrainFolderSource brain)
    {
        if (brain.BrainRoot is not { } root || !Directory.Exists(root)) return null;

        try
        {
            return new BrainNoteScan(
                root,
                BrainConventions.ReadIgnored(root),
                BrainConventions.ReadLayout(root),
                brain.Areas(),
                BrainConventions.ReadLens(root));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Every note of <paramref name="noteType"/> among the <see cref="Candidates"/> —
    /// with every deeper ignored folder walked too — that <paramref name="parse"/>
    /// reads as one: none from a top folder the Brain ignores, and each under a
    /// deeper ignored folder handed in as hidden. A note being written or synced
    /// right now is read on the next change.
    /// </summary>
    /// <param name="parse">Reads a note from its path, its text and whether it is
    /// hidden; null for a note that is not of the type.</param>
    public static IReadOnlyList<T> Read<T>(
        BrainNoteScan scan,
        string noteType,
        IEnumerable<string> indexed,
        IEnumerable<string> writtenInto,
        Func<string, string, bool, T?> parse,
        CancellationToken cancellationToken)
        where T : class
    {
        var candidates = Candidates(scan.Root, scan.Layout, noteType, indexed, [.. writtenInto, .. scan.Layout.IgnoredPaths], cancellationToken);
        return ReadAt(scan, noteType, candidates, parse, cancellationToken);
    }

    /// <summary>
    /// The notes of <paramref name="noteType"/> at <paramref name="paths"/>, from the
    /// Brain's root with <c>/</c>, that <paramref name="parse"/> reads as one, with
    /// <see cref="Read{T}"/>'s rules: none from a top folder the Brain ignores or a
    /// dot-folder, and each under a deeper ignored folder handed in as hidden.
    /// </summary>
    public static IReadOnlyList<T> ReadAt<T>(
        BrainNoteScan scan,
        string noteType,
        IEnumerable<string> paths,
        Func<string, string, bool, T?> parse,
        CancellationToken cancellationToken)
        where T : class
    {
        var hiddenFolders = scan.Layout.IgnoredPaths;
        var notes = new List<T>();
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Readable(scan, path)) continue;

            // A note that never names the type is no note of it: skipped before the
            // parse, which matters in a deep folder such as archive/processed.
            var hidden = hiddenFolders.Any(folder => Under(path, folder));
            if (ReadText(scan.Root, path) is { } text
                && text.Contains(noteType, StringComparison.OrdinalIgnoreCase)
                && parse(path, text, hidden) is { } note)
            {
                notes.Add(note);
            }
        }

        return notes;
    }

    /// <summary>Whether a typed-note view may read <paramref name="path"/>, from the
    /// Brain's root with <c>/</c>: never under a top folder the Brain ignores, such
    /// as <c>_templates</c>, nor in a dot-folder.</summary>
    public static bool Readable(BrainNoteScan scan, string path) => Readable(scan.IgnoredTop, path);

    /// <summary>Whether <paramref name="path"/> is under none of
    /// <paramref name="ignoredTop"/> and in no dot-folder.</summary>
    public static bool Readable(IReadOnlyCollection<string> ignoredTop, string path)
    {
        var segments = path.Split('/');
        return !ignoredTop.Contains(segments[0], StringComparer.OrdinalIgnoreCase)
            && !segments.Any(segment => segment.StartsWith('.'));
    }

    /// <summary>The <c>.md</c> files directly in each of <paramref name="folders"/>,
    /// from the Brain's root with <c>/</c> — no subfolder walked. A folder that is
    /// not there, or is taken away mid-read, adds nothing.</summary>
    public static IReadOnlyCollection<string> FilesIn(string root, IEnumerable<string> folders, CancellationToken cancellationToken)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            var full = Path.Combine([root, .. folder.Split('/')]);
            if (!Directory.Exists(full)) continue;

            try
            {
                foreach (var file in Directory.EnumerateFiles(full, "*.md", SearchOption.TopDirectoryOnly))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    files.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A folder taken away mid-read is read on the next change.
            }
        }

        return files;
    }

    /// <summary>The note at <paramref name="path"/> from the Brain's root, or null
    /// when it is gone or cannot be read now.</summary>
    public static string? ReadText(string root, string path)
    {
        var full = Path.Combine([root, .. path.Split('/')]);
        try
        {
            return File.Exists(full) ? File.ReadAllText(full) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The Brain's own <c>_templates/<paramref name="fileName"/></c>, or
    /// null when it has none or it cannot be read, so the shipped one stands in.</summary>
    public static async Task<string?> ReadTemplateAsync(string root, string fileName, CancellationToken cancellationToken)
    {
        var path = Path.Combine(root, BrainConventionTemplate.NoteTemplatesFolder, fileName);
        try
        {
            return File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes <paramref name="text"/> as a new note named <paramref name="fileName"/>
    /// into the folder <paramref name="where"/> picks, created never over another:
    /// a name that is taken gets the next free one (<see cref="BrainInbox.FreeName"/>).
    /// After it the source is told its content changed. A folder or file that
    /// cannot be written is a refusal naming <paramref name="what"/>.
    /// </summary>
    /// <param name="where">The folder from the Brain's root and the name of the
    /// area it is in; asked inside the guard, since it may read the folder.</param>
    public static async Task<BrainNoteWrite> WriteNewAsync(
        BrainFolderSource brain,
        string root,
        Func<(string Folder, string Area)> where,
        string fileName,
        string text,
        string what,
        CancellationToken cancellationToken)
    {
        var folder = "its folder";
        try
        {
            (folder, var area) = where();
            var fullRoot = Path.GetFullPath(root);

            Directory.CreateDirectory(Path.Combine([fullRoot, .. folder.Split('/')]));
            for (var attempt = 0; ; attempt++)
            {
                var relative = BrainInbox.FreeName(fullRoot, folder + "/" + fileName);
                var full = Path.Combine([fullRoot, .. relative.Split('/')]);
                try
                {
                    var stream = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await using (stream.ConfigureAwait(false))
                    {
                        await stream.WriteAsync(Utf8.GetBytes(text), cancellationToken).ConfigureAwait(false);
                    }

                    brain.NotifyContentChanged();
                    return BrainNoteWrite.To(relative, area);
                }
                catch (IOException) when (File.Exists(full) && attempt < 100)
                {
                    // Taken between the look and the write: the next free name.
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return BrainNoteWrite.Refused($"Could not write the {what} into {folder}: {exception.Message}");
        }
    }

    /// <summary>Whether <paramref name="path"/> is below <paramref name="folder"/>,
    /// both from the Brain's root.</summary>
    public static bool Under(string path, string folder) =>
        path.StartsWith(folder.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);
}

/// <summary>The Brain as a typed-note view reads it (<see cref="BrainTypedNotes.Scan"/>).</summary>
internal sealed record BrainNoteScan(
    string Root,
    IReadOnlyList<string> IgnoredTop,
    BrainLayout Layout,
    IReadOnlyList<BrainArea> Areas,
    IReadOnlyList<BrainLensFolder> Lens);
