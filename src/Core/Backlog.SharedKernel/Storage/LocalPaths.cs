using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

namespace Backlog.SharedKernel.Storage;

/// <summary>
/// Paths on this machine as its file system reads them: compared by its own rule for case, and
/// followed through every link to where a file really is — so a check that a file sits inside a
/// folder judges the file it would open, not the way the path is spelled.
/// </summary>
public static class LocalPaths
{
    /// <summary>The most links one path is followed through before it is taken as a loop — the
    /// limit a POSIX system puts on a path's symbolic links.</summary>
    internal const int MaxLinkHops = 40;

    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    /// <summary>How two paths compare here: without regard to case on Windows and macOS, whose
    /// file systems ignore it, and exactly elsewhere.</summary>
    public static StringComparison Comparison { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The comparer for <see cref="Comparison"/>, for a set or a dictionary of paths.</summary>
    public static StringComparer Comparer { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>
    /// Where <paramref name="path"/> really is: fully qualified, with every link on the way — a
    /// folder or the file itself, a junction or a symbolic link, absolute or relative, one leading
    /// to another — followed to what it leads to. Only links are followed
    /// (<see cref="FileSystemInfo.LinkTarget"/>), so a placeholder that is no link, such as a
    /// OneDrive file not yet downloaded, stays where it is.
    /// <para>
    /// Null when there is no answer to trust: a path that is not fully qualified, one that does
    /// not exist, a loop or a chain past <see cref="MaxLinkHops"/>, a folder that cannot be
    /// read, and a path on a network share or a link that leads to one — a UNC path, or a drive
    /// Windows maps to a share. Neither is looked at, since looking would hand the share this
    /// machine's credentials.
    /// </para>
    /// </summary>
    public static string? RealPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || IsNetwork(path)) return null;

        try
        {
            var current = Path.GetFullPath(path);
            var root = Path.GetPathRoot(current)!;
            var remaining = new Queue<string>(current[root.Length..].Split(Separators, StringSplitOptions.RemoveEmptyEntries));
            var reached = root;
            var hops = 0;

            while (remaining.TryDequeue(out var part))
            {
                var candidate = Path.Combine(reached, part);
                var target = LinkTargetOf(candidate);

                if (target is null)
                {
                    reached = candidate;
                    continue;
                }

                if (++hops > MaxLinkHops || IsNetwork(target)) return null;

                // A relative target leads from the folder the link sits in.
                var resolved = Path.GetFullPath(target, reached);
                if (IsNetwork(resolved)) return null;

                // Walk the target from its root, then whatever followed the link.
                var resolvedRoot = Path.GetPathRoot(resolved)!;
                remaining = new Queue<string>(resolved[resolvedRoot.Length..]
                    .Split(Separators, StringSplitOptions.RemoveEmptyEntries)
                    .Concat(remaining));
                reached = resolvedRoot;
            }

            return File.Exists(reached) || Directory.Exists(reached) ? reached : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Where the file or folder <paramref name="handle"/> holds open really is, as the file system
    /// itself answers for that handle (<c>GetFinalPathNameByHandleW</c>): every link on the way
    /// already followed, so a folder swapped for a link after a path was checked cannot pass the
    /// handle off as the file the check judged.
    /// <para>
    /// Null where there is no answer to trust: on any system but Windows, which has no such
    /// call; for a file on a network share (<c>\\?\UNC\</c>); and when the call fails.
    /// </para>
    /// </summary>
    public static string? FinalPath(SafeFileHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);

        if (!OperatingSystem.IsWindows() || handle.IsInvalid || handle.IsClosed) return null;

        try
        {
            var buffer = new char[260];

            while (true)
            {
                var length = NativeMethods.GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, NativeMethods.VolumeNameDos);
                if (length == 0) return null;

                // Too small: the answer is the size it needs, with its terminating null.
                if (length >= buffer.Length)
                {
                    if (length > short.MaxValue) return null;
                    buffer = new char[length];
                    continue;
                }

                return Undevice(new string(buffer, 0, (int)length));
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Where the file or folder at <paramref name="path"/> really is, as the file system answers
    /// for a handle opened on it (<see cref="FinalPath(SafeFileHandle)"/>). A folder is opened for
    /// its attributes alone, which is how Windows opens a folder at all.
    /// <para>
    /// Null for every path <see cref="RealPath"/> gives no answer for — asked first, so a path
    /// that is not fully qualified, missing, or on a network share is never opened — and
    /// wherever <see cref="FinalPath(SafeFileHandle)"/> gives none.
    /// </para>
    /// </summary>
    public static string? FinalPath(string? path)
    {
        if (RealPath(path) is null || !OperatingSystem.IsWindows()) return null;

        try
        {
            // As a device path, as .NET opens one itself, so a path past MAX_PATH opens too.
            // RealPath has refused a share, so this is a path on a drive.
            var full = Path.GetFullPath(path!);
            using var handle = NativeMethods.CreateFileW(
                IsSeparator(full[0]) ? full : @"\\?\" + full,
                NativeMethods.FileReadAttributes,
                NativeMethods.FileShareAll,
                IntPtr.Zero,
                NativeMethods.OpenExisting,
                NativeMethods.FileFlagBackupSemantics,
                IntPtr.Zero);

            return handle.IsInvalid ? null : FinalPath(handle);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or ArgumentException
            or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>
    /// The one spelling of where <paramref name="path"/> really is that a reader stores, and later
    /// holds an opened file's <see cref="OpenedFile.RealPath"/> to: on Windows the file system's
    /// own answer (<see cref="FinalPath(string)"/>), long names and all, so a short (8.3) spelling
    /// — a CI runner's <c>RUNNER~1</c> — names the same file the same way; elsewhere
    /// <see cref="RealPath"/>. Null wherever that gives no answer.
    /// </summary>
    public static string? CanonicalPath(string? path) =>
        OperatingSystem.IsWindows() ? FinalPath(path) : RealPath(path);

    /// <summary>
    /// <paramref name="path"/> opened for reading, others may read it too, with a way to ask where
    /// the opened file really is (<see cref="OpenedFile.RealPath"/>) — the one place a reader's
    /// "where did the open lead" is decided for each system. Null, and nothing opened, for a path
    /// <see cref="RealPath"/> gives no answer for: not fully qualified, missing, or on a network
    /// share, which opening would hand this machine's credentials.
    /// <para>
    /// Throws what opening the file throws: a reader tells a file another program holds open
    /// (<see cref="IOException"/>) from one that is gone.
    /// </para>
    /// </summary>
    /// <param name="path">The file, fully qualified.</param>
    /// <param name="useAsync">Whether the stream reads asynchronously.</param>
    public static OpenedFile? OpenReal(string? path, bool useAsync = false)
    {
        if (RealPath(path) is null) return null;

        var stream = new FileStream(path!, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, useAsync);

        return new OpenedFile(stream, path!, OperatingSystem.IsWindows() ? FinalPath(stream.SafeFileHandle) : null);
    }

    /// <summary>
    /// Whether the file at <paramref name="fullPath"/>, or any folder between it and
    /// <paramref name="rootPath"/>, is a symbolic link or a junction.
    /// <para>
    /// The root itself is not asked: it is the folder the person picked, and one kept behind a
    /// link of their own making is their arrangement, not an escape. Everything below it is
    /// reached by a path a caller sent, and a check of how that path is spelled says nothing
    /// about where it leads. A path that cannot be inspected counts as a link — refusing a file is
    /// cheaper than reading something that is not one.
    /// </para>
    /// </summary>
    public static bool PassesThroughLink(string rootPath, string fullPath)
    {
        try
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
            var below = new Stack<string>();
            below.Push(fullPath);

            for (var directory = Path.GetDirectoryName(fullPath);
                 directory is not null && directory.Length > root.Length;
                 directory = Path.GetDirectoryName(directory))
            {
                below.Push(directory);
            }

            // From the top, stopping at the first link: inspecting anything below one would follow
            // it, and one that leads to a network share would hand the share this machine's
            // credentials.
            while (below.TryPop(out var part))
            {
                if (LinkTargetOf(part) is not null) return true;
            }

            return false;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            // Nothing is there, so nothing there is a link; every folder above it was asked.
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return true;
        }
    }

    /// <summary>The path a final-path answer names, without its <c>\\?\</c> device prefix; null
    /// for one on a network share, or any other device than a drive.</summary>
    private static string? Undevice(string final)
    {
        const string device = @"\\?\";

        if (final.StartsWith(device + @"UNC\", StringComparison.OrdinalIgnoreCase)) return null;

        var path = final.StartsWith(device, StringComparison.Ordinal) ? final[device.Length..] : final;

        return path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && IsSeparator(path[2]) ? path : null;
    }

    /// <summary>What the link at <paramref name="path"/> names, as written; null when it is no
    /// link. Read off the link itself, file or folder alike: asking whether the path is a folder
    /// would follow the link to its target first. Throws when it is not there or cannot be read
    /// — <see cref="FileSystemInfo.LinkTarget"/> alone answers null for that, which would pass an
    /// unreadable link off as none.</summary>
    private static string? LinkTargetOf(string path)
    {
        var info = new FileInfo(path);

        return info.ResolveLinkTarget(returnFinalTarget: false) is null ? null : info.LinkTarget;
    }

    /// <summary>Whether <paramref name="path"/> may name a network share, on Windows: one that
    /// opens with two separators — <c>\\server\share</c>, <c>\\?\UNC\server\share</c>, or any other
    /// device path but one to a drive, such as <c>\\?\C:\</c> — and one on a drive Windows reports
    /// as a network drive: a mapped share, or a <c>subst</c> over one. A drive whose kind cannot
    /// be read counts as a network drive. Asking the kind of a drive reaches no share.</summary>
    private static bool IsNetwork(string path)
    {
        if (!OperatingSystem.IsWindows()) return false;

        string drive;
        if (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':')
        {
            drive = path[..2];
        }
        else if (path.Length >= 2 && IsSeparator(path[0]) && IsSeparator(path[1]))
        {
            var toDrive = path.Length >= 6 && path[2] is '?' or '.' && IsSeparator(path[3]) && char.IsAsciiLetter(path[4]) && path[5] == ':';
            if (!toDrive) return true;
            drive = path[4..6];
        }
        else
        {
            return false;
        }

        try
        {
            return new DriveInfo(drive).DriveType is DriveType.Network;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static bool IsSeparator(char c) => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;

    /// <summary>A file <see cref="OpenReal"/> opened, and where it really is.</summary>
    public sealed class OpenedFile : IDisposable, IAsyncDisposable
    {
        private readonly string _path;
        private readonly string? _handlesPath;

        internal OpenedFile(FileStream stream, string path, string? handlesPath)
        {
            Stream = stream;
            _path = path;
            _handlesPath = handlesPath;
        }

        /// <summary>The opened file, read from its start.</summary>
        public FileStream Stream { get; }

        /// <summary>
        /// Where the opened file really is, in <see cref="CanonicalPath"/>'s spelling, or null when
        /// there is no answer to trust. Ask it once the bytes are read. On Windows it is the
        /// handle's own answer, taken when the file was opened, so a folder swapped for a link at
        /// any moment before the open shows here. Elsewhere no handle answers that, so the path is
        /// asked again now: a link still in place drops the read, and one swapped and swapped back
        /// while the bytes were read is not seen.
        /// </summary>
        public string? RealPath() => OperatingSystem.IsWindows() ? _handlesPath : LocalPaths.RealPath(_path);

        public void Dispose() => Stream.Dispose();

        public ValueTask DisposeAsync() => Stream.DisposeAsync();
    }

    /// <summary>The two Windows calls <see cref="FinalPath(SafeFileHandle)"/> and
    /// <see cref="FinalPath(string)"/> make; never called elsewhere.</summary>
    private static class NativeMethods
    {
        internal const uint VolumeNameDos = 0x0;
        internal const uint FileReadAttributes = 0x80;
        internal const uint FileShareAll = 0x1 | 0x2 | 0x4;
        internal const uint OpenExisting = 3;
        internal const uint FileFlagBackupSemantics = 0x02000000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, [Out] char[] path, uint length, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern SafeFileHandle CreateFileW(
            string fileName, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    }
}
