using System.Globalization;
using System.Text;

using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>Answers <see cref="IBrainJournal"/> over the Brain folder: one file a day, appended a line at a time and rewritten only to mark a task line sent
/// (.devbook/domain/brain/domain.md#journal-day, local ADR 0092 §15). A Brain unset or missing is refused in <see cref="BrainFolderSource"/>'s words.</summary>
/// <remarks>Writes are serialised in this process, so the box, Ctrl+J and the end-of-day send never interleave on one file.
/// A task line is marked sent only once its capture succeeds, so a failed capture leaves it open for the next send.</remarks>
/// <param name="brain">The Brain folder, resolved on every call.</param>
/// <param name="capture">Makes one Inbox capture from a title and its notes, and answers why it could not, or null on success. Null in a host without an
/// Inbox, where the send refuses.</param>
public sealed class BrainJournalStore(BrainFolderSource brain, Func<string, string, CancellationToken, Task<string?>>? capture = null) : IBrainJournal
{
    /// <summary>The channel a journal task's Inbox capture is filed under.</summary>
    public const string InboxChannel = "journal";

    /// <summary>What a send answers in a host with no Inbox.</summary>
    public const string NoInbox = "There is no Inbox to send journal tasks to.";

    /// <summary>What an append of blank text answers.</summary>
    public const string NothingToWrite = "Type something to jot down.";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly BrainFolderSource _brain = brain ?? throw new ArgumentNullException(nameof(brain));
    /// <summary>One journal write at a time in the process, whichever instance
    /// writes: the box, Ctrl+J, the clarify queue and the end-of-day send. Reads take
    /// it too: a write cannot open a day a read holds open, nor a read one being written.</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public event Action? Changed;

    public bool Available => _brain.BrainFolderPresent();

    public IReadOnlyList<BrainJournalDay> Days() => Locked(DaysUnlocked);

    public (IReadOnlyList<BrainJournalLine> Lines, string? Markdown) ReadDay(DateOnly day) => Locked(() => ReadDayUnlocked(day));

    private static T Locked<T>(Func<T> read)
    {
        Gate.Wait();
        try
        {
            return read();
        }
        finally
        {
            Gate.Release();
        }
    }

    private IReadOnlyList<BrainJournalDay> DaysUnlocked()
    {
        if (_brain.BrainRoot is not { } root) return [];

        var folder = Path.Combine(root, BrainJournalText.Folder);
        if (!Directory.Exists(folder)) return [];

        var days = new List<BrainJournalDay>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.md", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (BrainJournalText.DayOf(relative) is not { } day) continue;

                days.Add(new BrainJournalDay(day, relative, BrainJournalText.Parse(ReadText(file)).Count));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A folder that went away mid-walk lists what was read.
        }

        return [.. days.OrderByDescending(day => day.Day)];
    }

    private (IReadOnlyList<BrainJournalLine> Lines, string? Markdown) ReadDayUnlocked(DateOnly day)
    {
        if (_brain.BrainRoot is not { } root) return ([], null);

        var path = FullPath(root, day);
        if (!File.Exists(path)) return ([], null);

        var markdown = ReadText(path);
        return (BrainJournalText.Parse(markdown), markdown);
    }

    public async Task<BrainJournalAppend> AppendAsync(BrainJournalEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var time = TimeOnly.FromDateTime(entry.At);
        var day = DateOnly.FromDateTime(entry.At);
        if (BrainJournalText.FormatLine(time, entry.Text, entry.Life, entry.IsTask, entry.Source) is null) return new BrainJournalAppend(null, false, NothingToWrite);

        return await WriteAsync(
            day,
            (root, markdown) => BrainJournalText.FormatLine(time, entry.Text, entry.Life, entry.IsTask, entry.Source, CopyPhotos(root, day, time, markdown, entry.Photos))!,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Copies each photo the day does not link yet into the day's <c>att/</c> folder
    /// and answers the links the line ends with, relative to the day's file. A photo
    /// is named for its day and time, <c>2026-11-30-1230.jpg</c>, then <c>-2</c>,
    /// <c>-3</c> for another photo of the same minute. A copy already there with the
    /// same bytes is that photo: it is not copied again, and it is not linked again
    /// when the day links it already — so a photo reaches the day once, however
    /// often it is offered. A photo that cannot be read is left out; the line keeps
    /// its words.
    /// </summary>
    private static List<string> CopyPhotos(string root, DateOnly day, TimeOnly time, string markdown, IReadOnlyList<BrainJournalPhoto> photos)
    {
        var links = new List<string>();
        if (photos.Count == 0) return links;

        var folder = Path.Combine(root, BrainJournalText.AttachmentFolder(day).Replace('/', Path.DirectorySeparatorChar));
        var stem = string.Create(CultureInfo.InvariantCulture, $"{day:yyyy-MM-dd}-{time:HHmm}");

        foreach (var photo in photos)
        {
            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(photo.SourcePath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            var extension = ExtensionOf(photo.Extension);
            for (var number = 1; ; number++)
            {
                var name = stem + (number == 1 ? string.Empty : "-" + number.ToString(CultureInfo.InvariantCulture)) + extension;
                var link = BrainJournalText.AttachmentFolderName + "/" + name;
                var target = Path.Combine(folder, name);

                if (File.Exists(target))
                {
                    if (!File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes)) continue;
                    if (!markdown.Contains(BrainJournalText.PhotoLink(link), StringComparison.Ordinal) && !links.Contains(link)) links.Add(link);
                    break;
                }

                Directory.CreateDirectory(folder);
                File.WriteAllBytes(target, bytes);
                links.Add(link);
                break;
            }
        }

        return links;
    }

    /// <summary>The extension a copy takes: letters and digits only, lower case, with
    /// its dot; <c>.jpg</c> when none is usable.</summary>
    private static string ExtensionOf(string? extension)
    {
        var clean = new string((extension ?? string.Empty).Where(char.IsAsciiLetterOrDigit).ToArray()).ToLowerInvariant();
        return clean.Length is > 0 and <= 8 ? "." + clean : ".jpg";
    }

    public Task<BrainJournalAppend> AppendLinesAsync(DateOnly day, string lines, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var block = lines.ReplaceLineEndings("\n").TrimEnd('\n');
        return block.Trim().Length == 0
            ? Task.FromResult(new BrainJournalAppend(null, false, NothingToWrite))
            : WriteAsync(day, (_, _) => block, cancellationToken);
    }

    /// <summary>Appends the line <paramref name="compose"/> makes — one line, or a
    /// composed entry of several — to the day's file, creating it from the template
    /// first. It is composed under the write gate, from the Brain's root and the day's
    /// text as it stands, so a photo is copied and linked against what the file
    /// already holds.</summary>
    private async Task<BrainJournalAppend> WriteAsync(DateOnly day, Func<string, string, string> compose, CancellationToken cancellationToken)
    {
        if (Unavailable() is { } reason) return new BrainJournalAppend(null, false, reason);

        var root = _brain.BrainRoot!;
        var path = FullPath(root, day);
        bool created;

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            created = !File.Exists(path);
            var markdown = created ? BrainJournalText.NewDay(Template(root), day) : ReadText(path);
            var newline = markdown.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var line = compose(root, markdown);
            await File.WriteAllTextAsync(path, BrainJournalText.Append(markdown, line.Replace("\n", newline, StringComparison.Ordinal)), Utf8NoBom, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new BrainJournalAppend(null, false, $"The journal could not be written: {exception.Message}");
        }
        finally
        {
            Gate.Release();
        }

        Written();
        return new BrainJournalAppend(BrainJournalText.DayPath(day), created, null);
    }

    public async Task<BrainJournalSend> SendTasksToInboxAsync(DateOnly through, CancellationToken cancellationToken = default)
    {
        if (capture is null) return new BrainJournalSend(0, NoInbox);
        if (Unavailable() is { } reason) return new BrainJournalSend(0, reason);

        var root = _brain.BrainRoot!;
        var sent = 0;
        string? error = null;

        await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Oldest first, so the Inbox receives a missed day's tasks before today's.
            foreach (var day in DaysUnlocked().Where(day => day.Day <= through).OrderBy(day => day.Day))
            {
                var path = Path.Combine(root, day.RelativePath);
                var markdown = ReadText(path);
                var changed = false;

                foreach (var line in BrainJournalText.Parse(markdown).Where(line => line.Task == BrainJournalTask.Open))
                {
                    var failed = await capture(line.Text, InboxNotes(day.Day, line), cancellationToken).ConfigureAwait(false);
                    if (failed is not null)
                    {
                        error = failed;
                        break;
                    }

                    // The capture is made: mark the line, and keep the mark even if a
                    // later line fails, so this one is never sent twice.
                    if (BrainJournalText.MarkSent(markdown, line.LineNumber, line.Raw) is { } marked)
                    {
                        markdown = marked;
                        changed = true;
                        sent++;
                    }
                }

                if (changed) await File.WriteAllTextAsync(path, markdown, Utf8NoBom, cancellationToken).ConfigureAwait(false);
                if (error is not null) break;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = $"The journal could not be written: {exception.Message}";
        }
        finally
        {
            Gate.Release();
        }

        if (sent > 0) Written();
        return new BrainJournalSend(sent, error);
    }

    /// <summary>
    /// The notes a task line's Inbox capture carries: where it came from, as a
    /// <c>#brain:</c> reference to the day's file (local ADR 0092 §13), the line and the
    /// time — the link back to the day and the line.
    /// </summary>
    public static string InboxNotes(DateOnly day, BrainJournalLine line)
    {
        ArgumentNullException.ThrowIfNull(line);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"From the journal of {day:dddd d MMMM yyyy}, line {line.LineNumber} at {line.Time:HH:mm}: #brain:{BrainJournalText.DayPath(day)}");
    }

    private string? Unavailable()
    {
        if (_brain.BrainRoot is null) return BrainFolderSource.NoBrainFolder;
        return _brain.BrainFolderPresent() ? null : $"The Brain folder {_brain.BrainRoot} is not there.";
    }

    private void Written()
    {
        Changed?.Invoke();
        // The Brain's database and every open pane learn of the new or changed day.
        _brain.NotifyContentChanged();
    }

    private static string FullPath(string root, DateOnly day) =>
        Path.Combine(root, BrainJournalText.DayPath(day).Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The Brain's own <c>_templates/journal.md</c>, else the shipped one.</summary>
    private static string Template(string root)
    {
        var own = Path.Combine(root, BrainConventionTemplate.NoteTemplatesFolder, "journal.md");
        if (File.Exists(own))
        {
            try
            {
                return ReadText(own);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Fall back to the shipped template.
            }
        }

        return BrainConventionTemplate.NoteTemplates.First(template => template.FileName == "journal.md").Content;
    }

    private static string ReadText(string path) => File.ReadAllText(path, Encoding.UTF8);
}
