using System.Globalization;
using System.Text;

using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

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

    /// <summary>The largest cover image the shelf reads, in bytes: it is handed to
    /// the view inline, as a <c>data:</c> URI.</summary>
    public const long MaxCoverBytes = 2 * 1024 * 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];

    private static readonly char[] UnsafeNameCharacters = [.. Path.GetInvalidFileNameChars().Union([':', '\\', '\0'])];

    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>How many resolved covers the shelf keeps before it starts over.</summary>
    private const int MaxCachedCovers = 256;

    /// <summary>How many characters of <c>data:</c> URIs the cover cache holds
    /// before it starts over: 64 MB of them.</summary>
    private const long MaxCachedCoverCharacters = 64L * 1024 * 1024;

    private long _cachedCoverCharacters;

    /// <summary>Covers already read, by full path, with the size and time they were
    /// read at: a reload asks for every cover again and reads only what changed.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, ((long Length, DateTime Written) Stamp, string Src)> _coverCache =
        new(StringComparer.OrdinalIgnoreCase);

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
            if (BrainConventions.HasType(row.Kind, BrainBooks.NoteType)) candidates.Add(row.Path.Replace('\\', '/'));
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

    public Task<string?> ReadCoverAsync(string bookPath, string cover, CancellationToken cancellationToken = default)
    {
        if (BrainBooks.CoverOf(cover) is not { } value || string.IsNullOrWhiteSpace(bookPath) || bookPath.Any(char.IsControl)) return Task.FromResult<string?>(null);
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)) return Task.FromResult<string?>(value);

        // Every file-system look - the root, the links, the stamp - runs off the
        // caller's thread, so a cover pass never blocks a renderer.
        return Task.Run(() => ReadCoverFileAsync(bookPath, value, cancellationToken), cancellationToken);
    }

    private async Task<string?> ReadCoverFileAsync(string bookPath, string value, CancellationToken cancellationToken)
    {
        if (_brain.BrainRoot is not { } root || !Directory.Exists(root)) return null;

        try
        {
            if (CoverFile(root, bookPath, value) is not { } file || CoverMediaType(file.FullName) is not { } mediaType) return null;

            // An unchanged file is not read again: the same path, size and time.
            var stamp = (file.Length, file.LastWriteTimeUtc);
            if (_coverCache.TryGetValue(file.FullName, out var cached) && cached.Stamp == stamp) return cached.Src;

            var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 81920, useAsync: true);
            byte[] bytes;
            await using (stream.ConfigureAwait(false))
            {
                if (stream.Length > MaxCoverBytes) return null;

                // At most one byte past the cap, so a file that grew since its
                // length was read is refused rather than read whole.
                var buffer = new byte[(int)Math.Min(stream.Length, MaxCoverBytes) + 1];
                var total = 0;
                int count;
                while (total < buffer.Length && (count = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken).ConfigureAwait(false)) > 0)
                {
                    total += count;
                }

                if (total > MaxCoverBytes) return null;
                bytes = buffer[..total];
            }

            var src = $"data:{mediaType};base64,{Convert.ToBase64String(bytes)}";
            Remember(file.FullName, stamp, src);
            return src;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A cover being synced right now, or a path the file system will not
            // take, draws the book without it until the next read.
            return null;
        }
    }

    /// <summary>Keeps a cover read, starting the cache over once it holds
    /// <see cref="MaxCachedCovers"/> covers or <see cref="MaxCachedCoverCharacters"/>
    /// characters of them.</summary>
    private void Remember(string fullPath, (long Length, DateTime Written) stamp, string src)
    {
        lock (_coverCache)
        {
            if (_coverCache.TryGetValue(fullPath, out var old)) _cachedCoverCharacters -= old.Src.Length;
            if (_coverCache.Count >= MaxCachedCovers || _cachedCoverCharacters + src.Length > MaxCachedCoverCharacters)
            {
                _coverCache.Clear();
                _cachedCoverCharacters = 0;
            }

            _coverCache[fullPath] = (stamp, src);
            _cachedCoverCharacters += src.Length;
        }
    }

    /// <summary>The file <paramref name="cover"/> names beside the note at
    /// <paramref name="bookPath"/>, or null when either leaves the Brain, it is not
    /// there, or it or any folder between it and the Brain's root is a link — a
    /// symbolic link, junction or other reparse point is never followed.</summary>
    private static FileInfo? CoverFile(string root, string bookPath, string cover)
    {
        if (Path.IsPathRooted(bookPath) || Path.IsPathRooted(cover)) return null;

        var fullRoot = Path.GetFullPath(root);
        var trimmedRoot = Path.TrimEndingDirectorySeparator(fullRoot);
        var inside = trimmedRoot + Path.DirectorySeparatorChar;

        var note = Path.GetFullPath(Path.Combine([fullRoot, .. bookPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)]));
        if (!note.StartsWith(inside, StringComparison.OrdinalIgnoreCase)) return null;

        var full = Path.GetFullPath(Path.Combine([Path.GetDirectoryName(note)!, .. cover.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)]));
        if (!full.StartsWith(inside, StringComparison.OrdinalIgnoreCase)) return null;

        var file = new FileInfo(full);
        if (!file.Exists || IsLink(file)) return null;

        for (var folder = file.Directory; folder is not null; folder = folder.Parent)
        {
            if (string.Equals(Path.TrimEndingDirectorySeparator(folder.FullName), trimmedRoot, StringComparison.OrdinalIgnoreCase)) return file;
            if (IsLink(folder)) return null;
        }

        return null;
    }

    private static bool IsLink(FileSystemInfo entry) =>
        entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null;

    private static string? CoverMediaType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".svg" => "image/svg+xml",
        _ => null,
    };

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
