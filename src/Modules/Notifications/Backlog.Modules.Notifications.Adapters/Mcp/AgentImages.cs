using System.Text;

using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel.Storage;

namespace Backlog.Modules.Notifications.Adapters.Mcp;

/// <summary>
/// The images an agent attaches to <c>notify</c> or <c>ask</c> by path (local ADR 0039 §8): which
/// paths this app reads, and what each file must be. One refused image refuses the call, named by
/// its place and rule, never by a path.
/// </summary>
/// <remarks>
/// The order is the protection: path text first (no share is ever touched), then the checkout,
/// then no link, then one open (<see cref="LocalPaths.OpenReal"/>) whose real path is re-checked.
/// Rule: .devbook/domain/notifications/requirements.md#requirement-only-a-file-in-a-registered-checkout-is-read
/// </remarks>
internal static class AgentImages
{
    /// <summary>The most bytes one of git's one-line pointer files is read for.</summary>
    private const int MaxPointerBytes = 32 * 1024;

    private const string GitFolder = ".git";
    private const string PointerPrefix = "gitdir:";

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];

    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    /// <summary>The images <paramref name="paths"/> name, in order, each with the real path of the
    /// file that was checked; or why the first bad one is refused. Empty for none.</summary>
    /// <param name="paths">The paths as the caller sent them.</param>
    /// <param name="body">The notification's body, which shares its bound with the references.</param>
    /// <param name="clones">The registered clones; null where the host composed none, which refuses
    /// every image. Asked only once every path's text has passed.</param>
    internal static Result<IReadOnlyList<NotificationImage>> Check(
        IReadOnlyList<string?>? paths, string? body, IRegisteredClones? clones)
    {
        if (paths is not { Count: > 0 }) return Result.Success<IReadOnlyList<NotificationImage>>([]);

        if (paths.Count > NotificationImage.MaxImages)
            return Invalid(NotificationImage.MaxImages + 1, $"a notification opens with at most {NotificationImage.MaxImages} images.");

        var full = new List<string>(paths.Count);

        foreach (var path in paths)
        {
            if (PlainLocalPath(path) is not { } plain) return NotificationsErrors.ImageNotAllowed(full.Count + 1);
            full.Add(plain);
        }

        return Files(full, Checkouts(clones), []);

        // One file after another, in call order; the first refused one refuses them all.
        Result<IReadOnlyList<NotificationImage>> Files(List<string> remaining, List<string> checkouts, List<NotificationImage> images)
        {
            if (images.Count == remaining.Count) return Fits(images);

            return CheckFile(remaining[images.Count], images.Count + 1, checkouts) switch
            {
                Ok<NotificationImage>(var image) => Files(remaining, checkouts, [.. images, image]),
                Failure failure => failure,
            };
        }

        // The body and its image references share the body's bound. The exchange would cut a
        // longer body; a caller can shorten it instead.
        Result<IReadOnlyList<NotificationImage>> Fits(List<NotificationImage> images) =>
            Encoding.UTF8.GetByteCount(body ?? string.Empty) + NotificationImage.ReferenceBytes(images) > NotificationText.MaxBodyBytes
                ? NotificationsErrors.ContentTooLong("body with its image references", NotificationText.MaxBodyBytes, "bytes of Markdown")
                : Result.Success<IReadOnlyList<NotificationImage>>(images);
    }

    /// <summary>
    /// <paramref name="path"/> with <c>.</c> and <c>..</c> resolved, when its text is a full path on
    /// a local fixed drive; null otherwise. Looks at no file: the kind of a drive is asked of
    /// Windows, which reaches no share.
    /// </summary>
    private static string? PlainLocalPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !IsPlain(path)) return null;

        try
        {
            var full = Path.GetFullPath(path);

            // Asked again of the answer: Windows may make a reserved name a device path.
            if (!IsPlain(full)) return null;

            return !OperatingSystem.IsWindows() || new DriveInfo(full[..2]).DriveType is DriveType.Fixed ? full : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Whether <paramref name="path"/> is full and, on Windows, starts at a drive letter
    /// with no other colon: so no UNC or device path, no drive-relative one, and no alternate data
    /// stream. Elsewhere it starts at one separator, not two.</summary>
    private static bool IsPlain(string path)
    {
        if (!Path.IsPathFullyQualified(path)) return false;

        if (!OperatingSystem.IsWindows()) return path.Length < 2 || path[1] != '/';

        return path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path.IndexOf(':', 2) < 0;
    }

    private static Result<NotificationImage> CheckFile(string full, int place, IReadOnlyList<string> checkouts)
    {
        // The deepest checkout holds it: a worktree inside its clone's folder is its own checkout.
        var checkout = checkouts.Where(folder => IsBelow(folder, full)).MaxBy(folder => folder.Length);

        if (checkout is null || PassesGitFolder(checkout, full) || LocalPaths.PassesThroughLink(checkout, full))
            return NotificationsErrors.ImageNotAllowed(place);

        try
        {
            // Null, and nothing opened, for a path that is absent or leads to a share.
            using var opened = LocalPaths.OpenReal(full);
            if (opened is null) return NotificationsErrors.ImageNotFound(place);

            var stream = opened.Stream;
            var head = new byte[12];
            var read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);

            // Both in the one spelling a later read holds the opened file to.
            var real = opened.RealPath();
            var root = LocalPaths.CanonicalPath(checkout);

            // The .git rule again on the real path: a short (8.3) name spells that folder otherwise.
            if (real is null || root is null || !IsBelow(root, real) || PassesGitFolder(root, real))
                return NotificationsErrors.ImageNotAllowed(place);

            var name = Path.GetFileName(real);

            if (!NotificationImage.IsAllowedName(name))
                return Invalid(place, $"a file name is one line of at most {NotificationImage.MaxNameLength} characters.");
            if (NotificationImage.ContentTypeFor(name) is not { } contentType)
                return Invalid(place, "an image is a png, jpeg or webp.");
            if (stream.Length is <= 0 or > NotificationImage.MaxBytes)
                return Invalid(place, "an image weighs at most 5 MB.");
            if (!HasSignature(contentType, head.AsSpan(0, read)))
                return Invalid(place, "the file's first bytes are not those of the type its extension names.");

            return new NotificationImage(name, contentType, stream.Length, real);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return NotificationsErrors.ImageNotFound(place);
        }
    }

    /// <summary>Whether <paramref name="head"/> opens the way a file of
    /// <paramref name="contentType"/> does, so a renamed or hard-linked secret is refused.</summary>
    private static bool HasSignature(string contentType, ReadOnlySpan<byte> head) => contentType switch
    {
        "image/png" => head.StartsWith(PngSignature),
        "image/jpeg" => head.StartsWith(JpegSignature),
        "image/webp" => head.Length >= 12 && head.StartsWith("RIFF"u8) && head[8..].StartsWith("WEBP"u8),
        _ => false,
    };

    /// <summary>The folders of every registered checkout: each clone's own, and each worktree of it
    /// whose <c>.git</c> file and the clone's metadata name each other.</summary>
    private static List<string> Checkouts(IRegisteredClones? clones)
    {
        var folders = new List<string>();

        foreach (var clone in clones?.List() ?? [])
        {
            if (Folder(clone.CloneDirectory) is not { } folder) continue;

            folders.Add(folder);
            folders.AddRange(WorktreesOf(folder));
        }

        return folders;
    }

    /// <summary>
    /// The worktrees of the clone at <paramref name="clone"/>. Git keeps one entry per worktree under
    /// <c>.git/worktrees/&lt;name&gt;</c>, whose <c>gitdir</c> file names the worktree's <c>.git</c>
    /// file, and that file's <c>gitdir:</c> line names the entry back. Both must hold: the entry
    /// alone could name any folder, and the worktree's file alone could claim any clone.
    /// </summary>
    private static List<string> WorktreesOf(string clone)
    {
        var worktrees = new List<string>();

        try
        {
            var entries = Path.Combine(clone, GitFolder, "worktrees");
            if (LocalPaths.RealPath(entries) is null) return worktrees;

            foreach (var entry in Directory.EnumerateDirectories(entries))
            {
                if (Pointer(Path.Combine(entry, "gitdir")) is not { } named
                    || Resolved(named, entry) is not { } gitFile
                    || !string.Equals(Path.GetFileName(gitFile), GitFolder, LocalPaths.Comparison)
                    || Path.GetDirectoryName(gitFile) is not { } namedWorktree
                    || Folder(namedWorktree) is not { } worktree
                    || !string.Equals(LocalPaths.RealPath(worktree), worktree, LocalPaths.Comparison))
                {
                    // The last: unlike a clone the person registered, a worktree's folder comes
                    // from metadata any local agent can write, so it may sit behind no link — not
                    // even one of the person's making — or a junction would lend it any folder.
                    continue;
                }

                if (Pointer(gitFile) is { } line
                    && line.StartsWith(PointerPrefix, StringComparison.Ordinal)
                    && Resolved(line[PointerPrefix.Length..].Trim(), worktree) is { } back
                    && string.Equals(back, Path.TrimEndingDirectorySeparator(entry), LocalPaths.Comparison))
                {
                    worktrees.Add(worktree);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Metadata that cannot be listed vouches for no further worktree.
        }

        return worktrees;
    }

    /// <summary>A checkout's folder in one spelling, or null for one whose text is not a plain
    /// local path, that leads to a share, or that is not there.</summary>
    private static string? Folder(string? path) =>
        PlainLocalPath(path) is { } plain && LocalPaths.RealPath(plain) is not null ? Path.TrimEndingDirectorySeparator(plain) : null;

    /// <summary>The trimmed text of a git pointer file, or null when it is not a small local file.</summary>
    private static string? Pointer(string path)
    {
        try
        {
            return LocalPaths.RealPath(path) is { } real && new FileInfo(real) is { Exists: true, Length: <= MaxPointerBytes }
                ? File.ReadAllText(real).Trim()
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The path a pointer names — relative to <paramref name="from"/>, as git may write
    /// it, or full — when it is a plain local one.</summary>
    private static string? Resolved(string named, string from)
    {
        try
        {
            return PlainLocalPath(Path.GetFullPath(named, from)) is { } plain ? Path.TrimEndingDirectorySeparator(plain) : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>Whether <paramref name="path"/> lies below <paramref name="folder"/>, by whole
    /// segments.</summary>
    private static bool IsBelow(string folder, string path)
    {
        var prefix = Path.TrimEndingDirectorySeparator(folder);
        if (!Path.EndsInDirectorySeparator(prefix)) prefix += Path.DirectorySeparatorChar;

        return path.Length > prefix.Length && path.StartsWith(prefix, LocalPaths.Comparison);
    }

    /// <summary>Whether a segment of <paramref name="path"/> below <paramref name="folder"/> is
    /// <c>.git</c>, in any case: what is in there is git's, not an image.</summary>
    private static bool PassesGitFolder(string folder, string path) =>
        path[Path.TrimEndingDirectorySeparator(folder).Length..]
            .Split(Separators, StringSplitOptions.RemoveEmptyEntries)
            .Contains(GitFolder, StringComparer.OrdinalIgnoreCase);

    private static Error Invalid(int place, string rule) =>
        NotificationsErrors.ImageInvalid($"Image {place}: {rule}");
}
