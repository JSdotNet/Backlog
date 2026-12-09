using System.Text;

using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// Answers <see cref="IBrainInbox"/> over the Brain folder the person picked: the
/// clarify queue's notes, and the moves it makes with one (local ADR 0076 §5,
/// ADR 0054). It is the Brain's third writer beside <see cref="BrainNoteWriter"/>
/// and <see cref="BrainNoteLinkWriter"/>, and does what tend-brain does
/// (<c>plugins/backlog-tools/skills/tend-brain/assets/filing.md</c>): the copy is
/// written first and never over another file, then the original — stamped
/// <c>filed: YYYY-MM-DD</c>, its words unchanged — is written to the processed
/// folder and removed from the inbox area.
/// <para>
/// The stamped original is written as a new file beside the processed ones and
/// the inbox file deleted after it, so a move that fails half way leaves the note
/// in the inbox rather than lost. A name already taken at either end gets the next
/// free one (<c>name-2.md</c>). After every move the source is told its content
/// changed, as after a capture.
/// </para>
/// </summary>
public sealed class BrainInbox : IBrainInbox
{
    /// <summary>What a move on a note outside the inbox area answers.</summary>
    public const string NotInInbox = "That is not a note in the Brain's inbox.";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly BrainFolderSource _brain;
    private readonly TimeProvider _clock;
    private readonly IBrainJournal _journal;

    /// <summary>One move at a time in the process, so two never take the same name.</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <param name="brain">The Brain folder.</param>
    /// <param name="clock">Today, and a journal line's time.</param>
    /// <param name="journal">The journal's one writer, which the Journal outcome
    /// appends through (local ADR 0076 §7); a journal over the same folder when
    /// none is given.</param>
    public BrainInbox(BrainFolderSource brain, TimeProvider? clock = null, IBrainJournal? journal = null)
    {
        ArgumentNullException.ThrowIfNull(brain);
        _brain = brain;
        _clock = clock ?? TimeProvider.System;
        _journal = journal ?? new BrainJournalStore(brain);
    }

    public async Task<IReadOnlyList<BrainInboxNote>> ListAsync(CancellationToken cancellationToken = default)
    {
        if (Inbox() is not { } inbox) return [];

        var folder = Path.Combine(inbox.Root, inbox.Folder.Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(folder)) return [];

        var notes = new List<BrainInboxNote>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.md", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var relative = Path.GetRelativePath(inbox.Root, file).Replace(Path.DirectorySeparatorChar, '/');
                if (relative.Split('/').Any(segment => segment.StartsWith('.'))) continue;

                try
                {
                    var text = await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false);
                    var written = DateOnly.FromDateTime(File.GetLastWriteTime(file));
                    notes.Add(BrainInboxNotes.Read(relative, text, written));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // A note held or taken away mid-walk waits for the next read.
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return notes;
        }

        return notes;
    }

    public Task<BrainInboxMove> FileAsync(string notePath, string folder, CancellationToken cancellationToken = default) =>
        MoveAsync(notePath, async (inbox, note, text, processed) =>
        {
            var home = BrainNoteDestinations.Resolve(folder, _brain.Areas(), inbox.Area) ?? UnderTopFolder(inbox.Root, folder);
            if (home is null) return (null, $"`{folder}` is not a folder of the Brain's areas, so {note.Path} is not filed.");
            if (string.Equals(home.Split('/')[0], inbox.Folder, StringComparison.OrdinalIgnoreCase))
            {
                return (null, $"{note.Path} is in the inbox already. Pick another home.");
            }

            var copy = FreeName(inbox.Root, home + "/" + note.Path.Split('/')[^1]);
            await WriteNewAsync(inbox.Root, copy, BrainInboxNotes.Copy(note, text, copy, processed), cancellationToken).ConfigureAwait(false);
            return (copy, null);
        }, cancellationToken);

    public Task<BrainInboxMove> JournalAsync(string notePath, CancellationToken cancellationToken = default) =>
        MoveAsync(notePath, async (_, note, _, processed) =>
        {
            var now = _clock.GetLocalNow();
            var day = DateOnly.FromDateTime(now.DateTime);
            var dayPath = BrainInboxNotes.JournalDayPath(day);

            // A retry after the entry landed and the stamp failed: the day holds it
            // already, so only the stamp and the move are left to do.
            if (BrainInboxNotes.JournalHolds(_journal.ReadDay(day).Markdown, note, dayPath, processed)) return (dayPath, null);

            // Through the journal, the one writer of a day's file: it creates the day
            // from the Brain's template and appends — never rewrites — under the lock
            // the entry box, Ctrl+J and the end-of-day send share.
            var lines = BrainInboxNotes.JournalLines(note, TimeOnly.FromDateTime(now.DateTime), dayPath, processed);
            var appended = await _journal.AppendLinesAsync(day, lines, cancellationToken).ConfigureAwait(false);
            return appended.Written ? (appended.RelativePath, null) : (null, appended.Error);
        }, cancellationToken);

    public Task<BrainInboxMove> ProcessAsync(string notePath, CancellationToken cancellationToken = default) =>
        MoveAsync(notePath, (_, _, _, _) => Task.FromResult<(string?, string?)>((null, null)), cancellationToken);

    /// <summary>
    /// The one shape of every move: find the note in the inbox, pick the processed
    /// name, run <paramref name="write"/> — the copy or the journal line — and
    /// only when it wrote, stamp the original into the processed folder and remove
    /// it from the inbox.
    /// </summary>
    private async Task<BrainInboxMove> MoveAsync(
        string notePath,
        Func<InboxPlace, BrainInboxNote, string, string, Task<(string? Written, string? Error)>> write,
        CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Inbox() is not { } inbox) return BrainInboxMove.Refused(BrainFolderSource.NoBrainFolder);
            if (Locate(inbox, notePath) is not { } relative) return BrainInboxMove.Refused(NotInInbox);

            var full = FullPath(inbox.Root, relative);
            string text;
            try
            {
                text = await File.ReadAllTextAsync(full, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return BrainInboxMove.Refused($"Could not read {relative}: {exception.Message}");
            }

            var note = BrainInboxNotes.Read(relative, text, DateOnly.FromDateTime(File.GetLastWriteTime(full)));
            var processed = FreeName(inbox.Root, BrainInboxNotes.ProcessedFolder + "/" + relative.Split('/')[^1]);

            try
            {
                var (written, error) = await write(inbox, note, text, processed).ConfigureAwait(false);
                if (error is not null) return BrainInboxMove.Refused(error);

                var day = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
                await WriteNewAsync(inbox.Root, processed, BrainInboxNotes.Stamp(text, day), cancellationToken).ConfigureAwait(false);
                File.Delete(full);

                _brain.NotifyContentChanged();
                return BrainInboxMove.Done(written, processed);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _brain.NotifyContentChanged();
                return BrainInboxMove.Refused($"Could not finish with {relative}: {exception.Message}");
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    private sealed record InboxPlace(string Root, string Folder, BrainArea Area);

    private InboxPlace? Inbox()
    {
        if (_brain.BrainRoot is not { } root || !Directory.Exists(root)) return null;

        try
        {
            var area = BrainNoteText.InboxArea(_brain.Areas(), BrainConventions.ReadIgnored(root));
            return new InboxPlace(Path.GetFullPath(root), area.Folder, area);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The note's path, <c>/</c>-separated, when it is a <c>.md</c> file
    /// under the inbox area and there; null otherwise.</summary>
    private static string? Locate(InboxPlace inbox, string? notePath)
    {
        if (string.IsNullOrWhiteSpace(notePath) || Path.IsPathRooted(notePath)) return null;

        var segments = notePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2 || segments.Any(s => s.StartsWith('.') || s.Contains(':', StringComparison.Ordinal))) return null;
        if (!string.Equals(segments[0], inbox.Folder, StringComparison.OrdinalIgnoreCase)) return null;
        if (!segments[^1].EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return null;

        var relative = string.Join('/', segments);
        var full = FullPath(inbox.Root, relative);
        var inside = inbox.Root.EndsWith(Path.DirectorySeparatorChar) ? inbox.Root : inbox.Root + Path.DirectorySeparatorChar;
        return full.StartsWith(inside, StringComparison.OrdinalIgnoreCase) && File.Exists(full) ? relative : null;
    }

    /// <summary>
    /// A home below a top folder the Brain already has that is no area — a lens
    /// folder such as <c>Work/</c> (ADR 0076 §2), which tend-brain may suggest
    /// filing under — or null. Plain segments only, as an area's home takes: never
    /// empty, a dot-folder, rooted or holding a colon; never the archive.
    /// </summary>
    private static string? UnderTopFolder(string root, string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || Path.IsPathRooted(folder)) return null;

        var segments = folder.Trim().Replace('\\', '/').Trim('/').Split('/');
        if (segments.Any(s => s.Length == 0 || s.StartsWith('.') || s.Trim().Length != s.Length || s.IndexOfAny([.. Path.GetInvalidFileNameChars(), ':']) >= 0)) return null;
        if (string.Equals(segments[0], "archive", StringComparison.OrdinalIgnoreCase)) return null;

        return Directory.Exists(Path.Combine(root, segments[0])) ? string.Join('/', segments) : null;
    }

    private static string FullPath(string root, string relative) =>
        Path.GetFullPath(Path.Combine([root, .. relative.Split('/')]));

    /// <summary><paramref name="relative"/>, or the first <c>name-N.md</c> beside
    /// it that no file takes — the rule filing names by, which <b>New meeting</b>
    /// names by too (<see cref="BrainMeetingStore"/>).</summary>
    internal static string FreeName(string root, string relative)
    {
        if (!File.Exists(FullPath(root, relative))) return relative;

        var folder = relative[..(relative.LastIndexOf('/') + 1)];
        var name = relative[folder.Length..];
        var stem = name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? name[..^3] : name;
        for (var n = 2; ; n++)
        {
            var candidate = $"{folder}{stem}-{n}.md";
            if (!File.Exists(FullPath(root, candidate))) return candidate;
        }
    }

    private static async Task WriteNewAsync(string root, string relative, string text, CancellationToken cancellationToken)
    {
        var full = FullPath(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var stream = new FileStream(full, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await using (stream.ConfigureAwait(false))
        {
            await stream.WriteAsync(Utf8.GetBytes(text), cancellationToken).ConfigureAwait(false);
        }
    }
}
