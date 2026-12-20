using System.Text;

using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>Answers <see cref="IBrainNoteLinkWriter"/> over the Brain folder the person picked (local ADR 0092 §11): the link writer beside <see cref="BrainNoteWriter"/>.
/// A note is named by its path relative to the Brain's root; one outside it, not <c>.md</c>, or not there is refused. Cancellation is thrown, never a refusal.</summary>
/// <remarks>Bytes in, bytes out: strict UTF-8, BOM kept aside, edited by <see cref="BrainNoteLinks.Append"/>, written to a dot-file and moved over the note.
/// One write at a time; a note changed since it was read is refused (best effort: the pane does not take this gate). The archive move (local ADR 0092 §12) is one
/// non-overwriting <see cref="File.Move(string, string, bool)"/> into the conventions' archive area; which note is finished is the caller's to decide.</remarks>
public sealed class BrainNoteLinkWriter : IBrainNoteLinkWriter
{
    /// <summary>What a link to a note path that names no note in the Brain answers.</summary>
    public const string NotANote = BrainRefusals.NotANote;

    /// <summary>What an archive move in a Brain without an archive area answers.</summary>
    public const string NoArchive = "This Brain has no archive area.";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly byte[] ByteOrderMark = [0xEF, 0xBB, 0xBF];

    /// <summary>What no segment of a note's path may hold: anything no file name
    /// may, on any platform, and a colon, which on NTFS names a stream.</summary>
    private static readonly char[] UnsafeNameCharacters = [.. Path.GetInvalidFileNameChars().Union([':', '\\', '\0'])];

    /// <summary>What a note that changed while it was being linked answers, after its path.</summary>
    public const string ChangedMeanwhile = "changed while it was being linked, so it is not written. Link it again.";

    private readonly BrainFolderSource _brain;

    /// <summary>One write or move at a time in the process, however many writers
    /// it holds, so two never read the same file.</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public BrainNoteLinkWriter(BrainFolderSource brain)
    {
        ArgumentNullException.ThrowIfNull(brain);
        _brain = brain;
    }

    public Task<BrainLinkWrite> AppendTaskAsync(string notePath, string taskId, CancellationToken cancellationToken = default) =>
        AppendAsync(notePath, BrainLinkField.Tasks, taskId, cancellationToken);

    private async Task<BrainLinkWrite> AppendAsync(string notePath, BrainLinkField field, string value, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await AppendLockedAsync(notePath, field, value, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<BrainLinkWrite> AppendLockedAsync(string notePath, BrainLinkField field, string value, CancellationToken cancellationToken)
    {
        if (Locate(notePath) is not { } note) return Refusal(notePath);
        if (note.Error is { } error) return BrainLinkWrite.Refused(error);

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
                return BrainLinkWrite.Refused($"{note.RelativePath} is not UTF-8 text, so it is not written.");
            }

            var edit = BrainNoteLinks.Append(text, field, value);
            switch (edit.Outcome)
            {
                case BrainLinkOutcome.Refused:
                    return BrainLinkWrite.Refused($"{note.RelativePath} is not linked: {edit.Error}");
                case BrainLinkOutcome.AlreadyPresent:
                    return BrainLinkWrite.AlreadyPresent(note.RelativePath);
            }

            var body = StrictUtf8.GetBytes(edit.Text!);
            var written = bom ? [.. ByteOrderMark, .. body] : body;

            var temporary = Path.Combine(Path.GetDirectoryName(note.FullPath)!, "." + Path.GetFileName(note.FullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                await File.WriteAllBytesAsync(temporary, written, cancellationToken).ConfigureAwait(false);

                var now = await File.ReadAllBytesAsync(note.FullPath, cancellationToken).ConfigureAwait(false);
                if (!now.AsSpan().SequenceEqual(bytes)) return BrainLinkWrite.Refused($"{note.RelativePath} {ChangedMeanwhile}");

                // Replace rather than move, so the note keeps its own creation time
                // and attributes and a sync client sees one file changed.
                File.Replace(temporary, note.FullPath, destinationBackupFileName: null);
            }
            finally
            {
                TryDelete(temporary);
            }

            _brain.NotifyContentChanged();
            return BrainLinkWrite.Appended(note.RelativePath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return BrainLinkWrite.Refused($"Could not write {note.RelativePath}: {exception.Message}");
        }
    }

    public async Task<BrainLinkWrite> ArchiveAsync(string notePath, CancellationToken cancellationToken = default)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return Archive(notePath);
        }
        finally
        {
            Gate.Release();
        }
    }

    private BrainLinkWrite Archive(string notePath)
    {
        if (Locate(notePath) is not { } note) return Refusal(notePath);
        if (note.Error is { } error) return BrainLinkWrite.Refused(error);

        var archive = _brain.Areas().FirstOrDefault(IsArchive);
        if (archive is null) return BrainLinkWrite.Refused(NoArchive);

        var segments = note.RelativePath.Split('/');
        if (string.Equals(segments[0], archive.Folder, StringComparison.OrdinalIgnoreCase))
        {
            return BrainLinkWrite.Refused($"{note.RelativePath} is in the archive already.");
        }

        var below = segments.Length > 1 ? segments[1..] : segments;
        var target = archive.Folder + "/" + string.Join('/', below);
        var targetPath = Path.Combine([note.Root, archive.Folder, .. below]);

        try
        {
            if (File.Exists(targetPath) || Directory.Exists(targetPath))
            {
                return BrainLinkWrite.Refused($"{target} is taken, so {note.RelativePath} is not moved.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
            File.Move(note.FullPath, targetPath, overwrite: false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return BrainLinkWrite.Refused($"Could not move {note.RelativePath} into {archive.Folder}: {exception.Message}");
        }

        _brain.NotifyContentChanged();
        return BrainLinkWrite.Moved(target);
    }

    /// <summary>Whether <paramref name="area"/> is the one the conventions name the
    /// archive — by its name or its folder.</summary>
    internal static bool IsArchive(BrainArea area) =>
        string.Equals(area.Name.Trim(), "Archive", StringComparison.OrdinalIgnoreCase)
        || string.Equals(area.Folder, "archive", StringComparison.OrdinalIgnoreCase);

    private sealed record BrainLinkTarget(string Root, string RelativePath, string FullPath, string? Error);

    private static BrainLinkWrite Refusal(string? notePath) =>
        BrainLinkWrite.Refused(string.IsNullOrWhiteSpace(notePath) ? NotANote : $"{notePath} is not a note in the Brain.");

    /// <summary>The note <paramref name="notePath"/> names, inside the Brain's root:
    /// null when the path cannot be one, a <see cref="BrainLinkTarget.Error"/> when the Brain
    /// is not set up.</summary>
    private BrainLinkTarget? Locate(string? notePath)
    {
        var location = _brain.Resolve(BrainConventions.FolderKey);
        if (!location.Available || location.FullPath is not { } root)
        {
            return new BrainLinkTarget(string.Empty, string.Empty, string.Empty, location.Message ?? BrainFolderSource.NoBrainFolder);
        }

        if (string.IsNullOrWhiteSpace(notePath) || Path.IsPathRooted(notePath)) return null;

        var segments = notePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(s => s.StartsWith('.') || s.IndexOfAny(UnsafeNameCharacters) >= 0)) return null;
        if (!segments[^1].EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;

        var fullRoot = Path.GetFullPath(root);
        var fullPath = Path.GetFullPath(Path.Combine([fullRoot, .. segments]));
        var inside = fullRoot.EndsWith(Path.DirectorySeparatorChar) ? fullRoot : fullRoot + Path.DirectorySeparatorChar;
        if (!fullPath.StartsWith(inside, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath)) return null;

        return new BrainLinkTarget(fullRoot, string.Join('/', segments), fullPath, null);
    }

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
