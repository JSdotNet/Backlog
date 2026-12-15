using System.Diagnostics;

using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// Answers <see cref="IBrainEvents"/> over the Brain folder the person picked
/// (<c>.devbook/domain/brain/features.md#events</c>). Read only: no file in the
/// Brain changes through it.
/// <para>
/// The sessions are every note the Brain's database knows as
/// <c>type: conference-session</c>, every note in the Events collection's own
/// folder, and every note in a deeper ignored folder, so <b>Show hidden</b> brings
/// one filed there back whatever the database holds (<see cref="BrainTypedNotes.Read{T}"/>).
/// The conference notes are every note the database knows as <c>type: conference</c>,
/// and every note in a folder holding a session or the folder above it — where a
/// conference note sits beside its sessions, so it is found before the database is
/// rebuilt.
/// </para>
/// <para>
/// A slide photo is read as a <c>data:</c> URI, as a book's cover is
/// (<see cref="BrainImageFiles"/>), and opened outside the app in what the machine
/// opens images with.
/// </para>
/// </summary>
public sealed class BrainEventsStore : IBrainEvents
{
    /// <summary>The largest slide photo the view reads, in bytes: it is handed to
    /// the view inline, and a phone's photo of a slide runs to several megabytes.</summary>
    public const long MaxPhotoBytes = 8 * 1024 * 1024;

    /// <summary>What a photo that is not an image in the Brain answers.</summary>
    public const string NoPhoto = "That image is not in the Brain.";

    private readonly BrainFolderSource _brain;
    private readonly Func<string, string?> _databaseFor;
    private readonly Func<string, string?> _openOutside;

    public BrainEventsStore(BrainFolderSource brain)
        : this(brain, BrainDatabaseLocation.ForBrainFolder, OpenWithShell)
    {
    }

    /// <param name="brain">The Brain folder.</param>
    /// <param name="databaseFor">Where that folder's database is: the app's storage
    /// by default. A test points it at a database it built, or at none.</param>
    /// <param name="openOutside">Opens a full file path outside the app; null when
    /// it opened, else why not. The shell by default; a test records the path.</param>
    public BrainEventsStore(BrainFolderSource brain, Func<string, string?> databaseFor, Func<string, string?> openOutside)
    {
        ArgumentNullException.ThrowIfNull(brain);
        ArgumentNullException.ThrowIfNull(databaseFor);
        ArgumentNullException.ThrowIfNull(openOutside);
        _brain = brain;
        _databaseFor = databaseFor;
        _openOutside = openOutside;
    }

    public Task<BrainEventsRead> ReadAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => Read(cancellationToken), cancellationToken);

    private BrainEventsRead Read(CancellationToken cancellationToken)
    {
        if (BrainTypedNotes.Scan(_brain) is not { } scan) return BrainEventsRead.Empty;

        var database = _databaseFor(scan.Root);
        var sessions = BrainTypedNotes.Read(
            scan,
            BrainEvents.NoteType,
            BrainTypedNotes.IndexedAt(database, BrainEvents.NoteType),
            [],
            (path, text, hidden) => BrainEvents.ParseSession(path, text, hidden, scan.Lens),
            cancellationToken);

        // A conference note sits beside its sessions, or in the folder above them:
        // `resources/techorama-2026/techorama-2026.md` over its sessions folder.
        // Only those folders' own files are read, never a subfolder, so an area is
        // never walked whole; the deeper ignored folders are walked as for every
        // typed note, so Show hidden finds a conference note filed there.
        var beside = sessions
            .Select(session => Parent(session.Path))
            .OfType<string>()
            .SelectMany(folder => new[] { folder, Parent(folder) })
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var candidates = BrainTypedNotes.Candidates(
            scan.Root,
            scan.Layout,
            BrainEvents.ConferenceType,
            BrainTypedNotes.IndexedAt(database, BrainEvents.ConferenceType),
            scan.Layout.IgnoredPaths,
            cancellationToken);

        var conferences = BrainTypedNotes.ReadAt(
            scan,
            BrainEvents.ConferenceType,
            candidates.Concat(BrainTypedNotes.FilesIn(scan.Root, beside, cancellationToken)).Distinct(StringComparer.OrdinalIgnoreCase),
            (path, text, hidden) => BrainEvents.ParseConference(path, text, hidden, scan.Lens),
            cancellationToken);

        return new BrainEventsRead(conferences, sessions);
    }

    private static string? Parent(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash > 0 ? path[..slash] : null;
    }

    public Task<string?> ReadPhotoAsync(string sessionPath, string target, CancellationToken cancellationToken = default) =>
        Task.Run(async () =>
        {
            if (PhotoFile(sessionPath, target) is not { } file || BrainImageFiles.MediaType(file.FullName) is not { } mediaType) return null;

            try
            {
                return await BrainImageFiles.ReadDataUriAsync(file, mediaType, MaxPhotoBytes, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A photo being synced right now draws the placeholder until the next read.
                return null;
            }
        }, cancellationToken);

    public Task<string?> OpenPhotoAsync(string sessionPath, string target, CancellationToken cancellationToken = default) =>
        Task.Run(() => PhotoFile(sessionPath, target) is { } file && Openable(file.FullName) ? _openOutside(file.FullName) : NoPhoto, cancellationToken);

    /// <summary>Whether the shell may open <paramref name="fullPath"/>: a raster image.
    /// An SVG is a document the shell may hand to a browser, scripts and all, so it
    /// is shown as a thumbnail and never opened.</summary>
    private static bool Openable(string fullPath) =>
        BrainImageFiles.MediaType(fullPath) is { } mediaType && !string.Equals(mediaType, "image/svg+xml", StringComparison.Ordinal);

    /// <summary>The image file a slide photo names, when it is an image inside the
    /// Brain (<see cref="BrainEvents.PhotoPath"/>, <see cref="BrainImageFiles.FileAt"/>)
    /// and outside every top folder the Brain ignores and every dot-folder.</summary>
    private FileInfo? PhotoFile(string sessionPath, string target)
    {
        if (string.IsNullOrWhiteSpace(sessionPath) || BrainEvents.PhotoPath(sessionPath, target) is not { } path) return null;
        if (_brain.BrainRoot is not { } root || !Directory.Exists(root)) return null;

        try
        {
            if (!BrainTypedNotes.Readable(BrainConventions.ReadIgnored(root), path)) return null;
            return BrainImageFiles.FileAt(root, path) is { } file && BrainImageFiles.MediaType(file.FullName) is not null ? file : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Opens <paramref name="fullPath"/> in what the machine opens it with.</summary>
    private static string? OpenWithShell(string fullPath)
    {
        try
        {
            using var started = Process.Start(new ProcessStartInfo(fullPath) { UseShellExecute = true, CreateNoWindow = true });
            return null;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return $"The image could not be opened: {exception.Message}";
        }
    }
}
