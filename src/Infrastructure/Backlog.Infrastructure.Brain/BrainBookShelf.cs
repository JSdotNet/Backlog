using System.Globalization;
using System.Text;

using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Infrastructure.Brain;

/// <summary>
/// Answers <see cref="IBrainBookShelf"/> over the Brain folder the person picked
/// (local ADR 0076 §6): the third writer into notes already in the Brain, beside
/// the capture writer and the link writer of ADR 0052, and like the link writer it
/// writes only what <see cref="BrainBooks"/> edits.
/// <para>
/// The books are every note the Brain's database knows as <c>type: book</c>, every
/// note in the Books collection's own top folder, and every note under
/// <c>resources/books/</c> — where <b>Add book</b> writes, so a book just added is
/// on the shelf before the database is rebuilt — each read from disk and kept only
/// when its own block says <c>type: book</c>. Ignored folders are left out.
/// </para>
/// <para>
/// An edit is read and written as bytes, as the link writer's is: strict UTF-8, the
/// byte order mark kept aside, the new text written to a dot-file beside the note
/// and moved over it, after a last look that the note did not change meanwhile.
/// One edit runs at a time. After a write the source is told its content changed.
/// </para>
/// </summary>
public sealed class BrainBookShelf : IBrainBookShelf
{
    /// <summary>The folder under the Resources area that <b>Add book</b> writes into.</summary>
    public const string BooksFolder = "books";

    /// <summary>What a path that names no note in the Brain answers.</summary>
    public const string NotABook = "That is not a book in the Brain.";

    /// <summary>What a book that changed while it was being written answers, after its path.</summary>
    public const string ChangedMeanwhile = "changed while it was being saved, so it is not written. Try again.";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];

    private static readonly char[] UnsafeNameCharacters = [.. Path.GetInvalidFileNameChars().Union([':', '\\', '\0'])];

    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly BrainFolderSource _brain;
    private readonly TimeProvider _time;

    public BrainBookShelf(BrainFolderSource brain, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(brain);
        _brain = brain;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The current month, <c>YYYY-MM</c>, on this machine's clock.</summary>
    public string CurrentMonth => _time.GetLocalNow().ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public Task<IReadOnlyList<BrainBook>> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => Read(cancellationToken), cancellationToken);

    private IReadOnlyList<BrainBook> Read(CancellationToken cancellationToken)
    {
        if (_brain.BrainRoot is not { } root || !Directory.Exists(root)) return [];

        var layout = BrainConventions.ReadLayout(root);
        var ignored = layout.IgnoredPaths;
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in BrainFolderSource.NoteTypesAt(BrainDatabaseLocation.ForBrainFolder(root)))
        {
            if (string.Equals(row.Kind, BrainBooks.NoteType, StringComparison.OrdinalIgnoreCase)) candidates.Add(row.Path.Replace('\\', '/'));
        }

        var folders = layout.Collections
            .Where(collection => string.Equals(collection.Collection.Type, BrainBooks.NoteType, StringComparison.OrdinalIgnoreCase) && collection.Folder is not null)
            .Select(collection => collection.Folder!)
            .Append(ResourcesFolder(layout) + "/" + BooksFolder);

        foreach (var folder in folders)
        {
            var full = Path.Combine(root, folder);
            if (!Directory.Exists(full)) continue;

            foreach (var file in Directory.EnumerateFiles(full, "*.md", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.Split('/').Any(segment => segment.StartsWith('.'))) continue;
                candidates.Add(relative);
            }
        }

        var books = new List<BrainBook>();
        foreach (var path in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ignored.Any(folder => Under(path, folder))) continue;

            var full = Path.Combine([root, .. path.Split('/')]);
            try
            {
                if (!File.Exists(full)) continue;
                if (BrainBooks.Parse(path, File.ReadAllText(full)) is { } book) books.Add(book);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A note being written or synced right now is read on the next change.
            }
        }

        return BrainBooks.Sort(books);
    }

    public Task<BrainBookWrite> SetRatingAsync(string path, int rating, CancellationToken cancellationToken = default) =>
        EditAsync(path, text => BrainBooks.SetRating(text, rating), cancellationToken);

    public Task<BrainBookWrite> SetNoteAsync(string path, string? note, CancellationToken cancellationToken = default) =>
        EditAsync(path, text => BrainBooks.SetNote(text, note), cancellationToken);

    public Task<BrainBookWrite> MarkReadAsync(string path, CancellationToken cancellationToken = default) =>
        EditAsync(path, text => BrainBooks.MarkRead(text, CurrentMonth), cancellationToken);

    public async Task<BrainBookWrite> AddAsync(BrainBookDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var location = _brain.Resolve(BrainConventions.FolderKey);
            if (!location.Available || location.FullPath is not { } root)
            {
                return BrainBookWrite.Refused(location.Message ?? BrainFolderSource.NoBrainFolder);
            }

            if (BrainNoteText.TitleOf(draft.Title) is not { } title) return BrainBookWrite.Refused("A book needs a title.");

            var templatePath = Path.Combine(root, "_templates", "book.md");
            string? template = null;
            try
            {
                if (File.Exists(templatePath)) template = await File.ReadAllTextAsync(templatePath, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // The shipped fields stand in for a template that cannot be read.
            }

            var composed = BrainBooks.Compose(draft, template, CurrentMonth);
            if (composed.Text is not { } text) return BrainBookWrite.Refused(composed.Error!);

            var folder = ResourcesFolder(BrainConventions.ReadLayout(root)) + "/" + BooksFolder;
            var directory = Path.Combine([root, .. folder.Split('/')]);
            var stem = BrainNoteText.FileStemFor(title);

            try
            {
                Directory.CreateDirectory(directory);
                for (var attempt = 1; ; attempt++)
                {
                    var name = attempt == 1 ? stem : $"{stem}-{attempt}";
                    var full = Path.Combine(directory, name + ".md");
                    try
                    {
                        var stream = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        await using (stream.ConfigureAwait(false))
                        {
                            var bytes = StrictUtf8.GetBytes(text);
                            await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                        }

                        _brain.NotifyContentChanged();
                        return BrainBookWrite.To(folder + "/" + name + ".md");
                    }
                    catch (IOException) when (File.Exists(full) && attempt < 1000)
                    {
                        // Taken: the next free name.
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return BrainBookWrite.Refused($"Could not write the book into {folder}: {exception.Message}");
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>The Resources area's folder on disk — the area named Resources, or
    /// with the folder <c>resources</c> — else <c>resources</c>.</summary>
    private static string ResourcesFolder(BrainLayout layout) =>
        layout.Areas
            .Select(tab => tab.Area)
            .FirstOrDefault(area => string.Equals(area.Name.Trim(), "Resources", StringComparison.OrdinalIgnoreCase)
                || string.Equals(area.Folder, "resources", StringComparison.OrdinalIgnoreCase))
            ?.Folder ?? "resources";

    private async Task<BrainBookWrite> EditAsync(string path, Func<string, BrainFieldEdit> edit, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await EditLockedAsync(path, edit, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<BrainBookWrite> EditLockedAsync(string path, Func<string, BrainFieldEdit> edit, CancellationToken cancellationToken)
    {
        var location = _brain.Resolve(BrainConventions.FolderKey);
        if (!location.Available || location.FullPath is not { } root)
        {
            return BrainBookWrite.Refused(location.Message ?? BrainFolderSource.NoBrainFolder);
        }

        if (Locate(root, path) is not { } note) return BrainBookWrite.Refused(NotABook);

        try
        {
            var bytes = await File.ReadAllBytesAsync(note.FullPath, cancellationToken).ConfigureAwait(false);
            var bom = bytes.AsSpan().StartsWith(ByteOrderMark);

            string text;
            try
            {
                text = StrictUtf8.GetString(bytes, bom ? ByteOrderMark.Length : 0, bytes.Length - (bom ? ByteOrderMark.Length : 0));
            }
            catch (DecoderFallbackException)
            {
                return BrainBookWrite.Refused($"{note.RelativePath} is not UTF-8 text, so it is not written.");
            }

            if (BrainBooks.Parse(note.RelativePath, text) is null) return BrainBookWrite.Refused(NotABook);

            var edited = edit(text);
            if (edited.Text is not { } changed) return BrainBookWrite.Refused($"{note.RelativePath} is not saved: {edited.Error}");
            if (string.Equals(changed, text, StringComparison.Ordinal)) return BrainBookWrite.To(note.RelativePath);

            var body = StrictUtf8.GetBytes(changed);
            var written = bom ? [.. ByteOrderMark, .. body] : body;

            var temporary = Path.Combine(Path.GetDirectoryName(note.FullPath)!, "." + Path.GetFileName(note.FullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                await File.WriteAllBytesAsync(temporary, written, cancellationToken).ConfigureAwait(false);

                var now = await File.ReadAllBytesAsync(note.FullPath, cancellationToken).ConfigureAwait(false);
                if (!now.AsSpan().SequenceEqual(bytes)) return BrainBookWrite.Refused($"{note.RelativePath} {ChangedMeanwhile}");

                File.Replace(temporary, note.FullPath, destinationBackupFileName: null);
            }
            finally
            {
                TryDelete(temporary);
            }

            _brain.NotifyContentChanged();
            return BrainBookWrite.To(note.RelativePath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return BrainBookWrite.Refused($"Could not write {note.RelativePath}: {exception.Message}");
        }
    }

    private sealed record BookFile(string RelativePath, string FullPath);

    /// <summary>The note <paramref name="path"/> names inside <paramref name="root"/>,
    /// or null when it cannot be one or is not there.</summary>
    private static BookFile? Locate(string root, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path)) return null;

        var segments = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(s => s.StartsWith('.') || s.IndexOfAny(UnsafeNameCharacters) >= 0)) return null;
        if (!segments[^1].EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;

        var fullRoot = Path.GetFullPath(root);
        var fullPath = Path.GetFullPath(Path.Combine([fullRoot, .. segments]));
        var inside = fullRoot.EndsWith(Path.DirectorySeparatorChar) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(inside, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath)) return null;

        return new BookFile(string.Join('/', segments), fullPath);
    }

    private static bool Under(string path, string folder) =>
        path.StartsWith(folder.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A dot-file is never indexed; it is left rather than failing a write that landed.
        }
    }
}
