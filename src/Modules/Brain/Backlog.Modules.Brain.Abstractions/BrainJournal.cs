using System.Globalization;
using System.Text.RegularExpressions;

namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// A journal day's file and its lines (local ADR 0076 §7,
/// <c>.devbook/domain/brain/features.md#journal</c>): one file a day,
/// <c>journal/YYYY/MM/YYYY-MM-DD.md</c>, of lines <c>- HH:MM &lt;text&gt;</c>. A
/// line may end with <c>#work</c> or <c>#personal</c>, which is its life, and
/// <c>#phone</c> when the phone wrote it; it starts with <c>[ ]</c> after its time
/// when it is a task, and with <c>[&gt;]</c> once that task was sent to the Inbox.
/// A line the phone sent a photo with ends with a Markdown image link, after its
/// tags, to the photo's copy in the month's <c>att/</c> folder:
/// <c>- 12:30 Lunch walk #work #phone ![](att/2026-11-30-1230.jpg)</c>.
/// Every other line of the file is the person's and is read past.
/// </summary>
public static partial class BrainJournalText
{
    /// <summary>The top folder every journal day sits under, from the Brain's root.</summary>
    public const string Folder = "journal";

    /// <summary>The note <c>type</c> a journal day's <c>meta</c> block names.</summary>
    public const string NoteType = "journal";

    /// <summary>The tag a line the phone wrote ends with.</summary>
    public const string PhoneTag = "#phone";

    /// <summary>The folder, beside a month's day files, that holds the photos its lines link to.</summary>
    public const string AttachmentFolderName = "att";

    /// <summary>The folder a day's photos are copied into, from the Brain's root, with
    /// forward slashes: <c>journal/2026/11/att</c>. A line links to a photo in it as
    /// <c>att/&lt;name&gt;</c>, relative to the day's file beside it.</summary>
    public static string AttachmentFolder(DateOnly day) =>
        string.Create(CultureInfo.InvariantCulture, $"{Folder}/{day:yyyy}/{day:MM}/{AttachmentFolderName}");

    /// <summary>The day's file, from the Brain's root, with forward slashes:
    /// <c>journal/2026/11/2026-11-30.md</c>.</summary>
    public static string DayPath(DateOnly day) =>
        string.Create(CultureInfo.InvariantCulture, $"{Folder}/{day:yyyy}/{day:MM}/{day:yyyy-MM-dd}.md");

    /// <summary>The day a path names, when it is a journal day's file —
    /// <c>journal/YYYY/MM/YYYY-MM-DD.md</c> in either separator and any case of the
    /// folder — else null.</summary>
    public static DateOnly? DayOf(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return null;

        var match = DayPathPattern().Match(relativePath.Replace('\\', '/'));
        if (!match.Success) return null;

        return DateOnly.TryParseExact(match.Groups["day"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
               && string.Equals(match.Groups["year"].Value, day.ToString("yyyy", CultureInfo.InvariantCulture), StringComparison.Ordinal)
               && string.Equals(match.Groups["month"].Value, day.ToString("MM", CultureInfo.InvariantCulture), StringComparison.Ordinal)
            ? day
            : null;
    }

    /// <summary>The journal lines of <paramref name="markdown"/>, in file order.
    /// A line that is no <c>- HH:MM</c> entry is no entry.</summary>
    public static IReadOnlyList<BrainJournalLine> Parse(string? markdown)
    {
        if (string.IsNullOrEmpty(markdown)) return [];

        var lines = SplitLines(markdown);
        var entries = new List<BrainJournalLine>();
        for (var index = 0; index < lines.Length; index++)
        {
            if (ParseLine(lines[index], index + 1) is { } entry) entries.Add(entry);
        }

        return entries;
    }

    /// <summary>One line as an entry, or null when it is none.</summary>
    /// <param name="line">The line, without its line break.</param>
    /// <param name="lineNumber">Its number in the file, from 1.</param>
    public static BrainJournalLine? ParseLine(string line, int lineNumber)
    {
        ArgumentNullException.ThrowIfNull(line);

        var match = EntryPattern().Match(line);
        if (!match.Success) return null;
        if (!TimeOnly.TryParseExact(match.Groups["time"].Value, ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return null;

        var task = match.Groups["mark"].Success
            ? match.Groups["mark"].Value == ">" ? BrainJournalTask.Sent : BrainJournalTask.Open
            : BrainJournalTask.None;

        // The photos the line ends with, then the trailing tags before them, read from
        // the end: a life, and whether the phone wrote it.
        var text = match.Groups["text"].Value.TrimEnd();
        var photos = new List<string>();
        while (TrailingPhoto().Match(text) is { Success: true } photo)
        {
            photos.Insert(0, photo.Groups["path"].Value);
            text = text[..photo.Index].TrimEnd();
        }

        string? life = null;
        var source = BrainJournalSource.Desktop;
        while (TrailingTag().Match(text) is { Success: true } tag)
        {
            var name = tag.Groups["tag"].Value.ToLowerInvariant();
            if (name == "phone") source = BrainJournalSource.Phone;
            else life ??= BrainLife.Parse(name);
            text = text[..tag.Index].TrimEnd();
        }

        return new BrainJournalLine(lineNumber, time, text, life, task, source, line) { Photos = photos };
    }

    /// <summary>
    /// The line an entry is written as: <c>- HH:MM [ ] text #work #phone</c>, the
    /// task mark only for a task, the life tag only for a life, the phone's tag only
    /// when the phone wrote it, and last an image link to each of
    /// <paramref name="photos"/> — paths relative to the day's file, <c>att/…</c>.
    /// The text is one line: its breaks and runs of whitespace fold into single
    /// spaces, so nothing typed becomes a second line. Null for text that is blank
    /// once folded.
    /// </summary>
    public static string? FormatLine(TimeOnly time, string? text, string? life, bool isTask, BrainJournalSource source = BrainJournalSource.Desktop, IReadOnlyList<string>? photos = null)
    {
        var words = Fold(text);
        if (words.Length == 0) return null;

        var line = "- " + time.ToString("HH:mm", CultureInfo.InvariantCulture) + " " + (isTask ? "[ ] " : string.Empty) + words;
        if (BrainLife.Parse(life) is { } known && !EndsWithTag(words, known)) line += " #" + known;
        if (source == BrainJournalSource.Phone) line += " " + PhoneTag;
        foreach (var photo in photos ?? []) line += " " + PhotoLink(photo);
        return line;
    }

    /// <summary>
    /// <paramref name="markdown"/> with <paramref name="line"/> appended as the last
    /// line, the file's own line ending kept and a final line break added after it.
    /// </summary>
    public static string Append(string markdown, string line)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        ArgumentNullException.ThrowIfNull(line);

        var newline = markdown.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var body = markdown.Length == 0 || markdown.EndsWith('\n') ? markdown : markdown + newline;
        return body + line + newline;
    }

    /// <summary>
    /// <paramref name="markdown"/> with the task on line <paramref name="lineNumber"/>
    /// marked sent — its <c>[ ]</c> turned to <c>[&gt;]</c> and every other character
    /// of the file as it was — or null when that line is no longer the open task
    /// <paramref name="expected"/> read, because the file changed since.
    /// </summary>
    public static string? MarkSent(string markdown, int lineNumber, string expected)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        ArgumentNullException.ThrowIfNull(expected);

        var start = 0;
        for (var number = 1; number < lineNumber; number++)
        {
            var next = markdown.IndexOf('\n', start);
            if (next < 0) return null;
            start = next + 1;
        }

        var end = markdown.IndexOf('\n', start);
        var line = (end < 0 ? markdown[start..] : markdown[start..end]).TrimEnd('\r');
        if (!string.Equals(line, expected, StringComparison.Ordinal)) return null;
        if (ParseLine(line, lineNumber) is not { Task: BrainJournalTask.Open }) return null;

        var mark = line.IndexOf("[ ]", StringComparison.Ordinal);
        return markdown[..(start + mark)] + "[>]" + markdown[(start + mark + 3)..];
    }

    /// <summary>The day's first content: <paramref name="template"/> — the Brain's
    /// <c>_templates/journal.md</c>, or the shipped one — with every
    /// <c>YYYY-MM-DD</c> in it the day, ending in a line break.</summary>
    public static string NewDay(string template, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(template);

        var text = template.Replace("YYYY-MM-DD", day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.Ordinal);
        return text.EndsWith('\n') ? text : text + "\n";
    }

    /// <summary>The Markdown image link a line ends with for a photo at
    /// <paramref name="path"/>, relative to the day's file: <c>![](att/…)</c>.</summary>
    public static string PhotoLink(string path) => "![](" + path + ")";

    private static string[] SplitLines(string markdown) =>
        markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    private static string Fold(string? text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty : Whitespace().Replace(text.Trim(), " ");

    private static bool EndsWithTag(string words, string life) =>
        words.EndsWith("#" + life, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^- (?<time>\d{1,2}:\d{2})(?: \[(?<mark>[ >])\])?(?: (?<text>.*))?$")]
    private static partial Regex EntryPattern();

    [GeneratedRegex(@"(?:^|\s)#(?<tag>work|personal|phone)$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingTag();

    [GeneratedRegex(@"(?:^|\s)!\[[^\]]*\]\((?<path>[^)\s]+)\)$")]
    private static partial Regex TrailingPhoto();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"(?:^|/)journal/(?<year>\d{4})/(?<month>\d{2})/(?<day>\d{4}-\d{2}-\d{2})\.md$", RegexOptions.IgnoreCase)]
    private static partial Regex DayPathPattern();
}

/// <summary>Whether a journal line is a task, and whether it was sent.</summary>
public enum BrainJournalTask
{
    /// <summary>A plain line.</summary>
    None,

    /// <summary><c>[ ]</c>: a task not yet sent to the Inbox.</summary>
    Open,

    /// <summary><c>[&gt;]</c>: a task sent to the Inbox.</summary>
    Sent,
}

/// <summary>Which device wrote a journal line.</summary>
public enum BrainJournalSource
{
    /// <summary>Typed on the desktop: the line carries no source tag.</summary>
    Desktop,

    /// <summary>Typed on the phone and appended here: the line ends with
    /// <see cref="BrainJournalText.PhoneTag"/>.</summary>
    Phone,
}

/// <summary>One entry of a journal day.</summary>
/// <param name="LineNumber">Its line in the file, from 1.</param>
/// <param name="Time">The time it was written.</param>
/// <param name="Text">Its words, without the task mark and the trailing tags.</param>
/// <param name="Life">Its life from its tag, or null for none.</param>
/// <param name="Task">Whether it is a task, and whether it was sent.</param>
/// <param name="Source">Which device wrote it.</param>
/// <param name="Raw">The line as it stands in the file.</param>
public sealed record BrainJournalLine(
    int LineNumber,
    TimeOnly Time,
    string Text,
    string? Life,
    BrainJournalTask Task,
    BrainJournalSource Source,
    string Raw)
{
    /// <summary>The photos the line links to, in order, as written: paths relative to
    /// the day's file, <c>att/…</c>. Empty for a line with none.</summary>
    public IReadOnlyList<string> Photos { get; init; } = [];
}

/// <summary>One journal day as the days list shows it.</summary>
/// <param name="Day">The day.</param>
/// <param name="RelativePath">Its file, from the Brain's root.</param>
/// <param name="EntryCount">How many entries it holds.</param>
public sealed record BrainJournalDay(DateOnly Day, string RelativePath, int EntryCount);

/// <summary>A line to append to a journal day.</summary>
/// <param name="At">When it was written, in the writer's local time: its day picks
/// the file and its time is the line's.</param>
/// <param name="Text">What was typed.</param>
/// <param name="Life">The life to tag it with — the lens's, or the phone's —
/// or null for none.</param>
/// <param name="IsTask">Whether it is a task: <c>[ ]</c> after its time.</param>
/// <param name="Source">Which device wrote it.</param>
public sealed record BrainJournalEntry(
    DateTime At,
    string Text,
    string? Life = null,
    bool IsTask = false,
    BrainJournalSource Source = BrainJournalSource.Desktop)
{
    /// <summary>Photos sent with the line: each is copied into the day's
    /// <see cref="BrainJournalText.AttachmentFolder"/> and linked at the line's end,
    /// unless the day already links that photo.</summary>
    public IReadOnlyList<BrainJournalPhoto> Photos { get; init; } = [];
}

/// <summary>A photo to go with a journal line.</summary>
/// <param name="SourcePath">Where the photo is on this machine.</param>
/// <param name="Extension">The extension its copy takes, with its dot: <c>.jpg</c>.</param>
public sealed record BrainJournalPhoto(string SourcePath, string Extension);

/// <summary>What an append did.</summary>
/// <param name="RelativePath">The day's file, from the Brain's root; null when
/// nothing was written.</param>
/// <param name="Created">Whether the append created the day's file.</param>
/// <param name="Error">Why nothing was written; null on success.</param>
public sealed record BrainJournalAppend(string? RelativePath, bool Created, string? Error)
{
    /// <summary>Whether the line was written.</summary>
    public bool Written => Error is null && RelativePath is not null;
}

/// <summary>What a send to the Inbox did.</summary>
/// <param name="Sent">How many task lines became Inbox captures and were marked sent.</param>
/// <param name="Error">Why the send stopped, or null.</param>
public sealed record BrainJournalSend(int Sent, string? Error);

/// <summary>
/// The Brain's journal (local ADR 0076 §7): its days, a day's entries, the
/// appender, and the end-of-day send of its task lines to the Inbox. The one
/// writer of a journal file. The phone's lines reach a day through
/// <see cref="AppendAsync"/> with <see cref="BrainJournalSource.Phone"/>, called by
/// the journal note kind's intake for each line the day's file lacks.
/// </summary>
public interface IBrainJournal
{
    /// <summary>Whether a Brain folder is set and there, so the journal can be
    /// read and written.</summary>
    bool Available { get; }

    /// <summary>Every journal day in the Brain, newest first, with its entry count.
    /// Walks the journal folder: ask it off the render thread.</summary>
    IReadOnlyList<BrainJournalDay> Days();

    /// <summary>The day's entries in file order, and the file's text; empty when
    /// the day has no file.</summary>
    (IReadOnlyList<BrainJournalLine> Lines, string? Markdown) ReadDay(DateOnly day);

    /// <summary>Appends <paramref name="entry"/> to its day's file, creating the
    /// file from the Brain's <c>_templates/journal.md</c> — or the shipped template —
    /// on the day's first entry. Each of its photos the day does not link yet is
    /// copied into the day's <c>att/</c> folder and linked at the line's end.
    /// Raises <see cref="Changed"/>.</summary>
    Task<BrainJournalAppend> AppendAsync(BrainJournalEntry entry, CancellationToken cancellationToken = default);

    /// <summary>Appends <paramref name="lines"/> — an entry a caller composed
    /// itself, such as the clarify queue's Journal outcome, its first line
    /// <c>- HH:MM …</c> and the rest indented under it — to the day's file as
    /// written, creating the file as <see cref="AppendAsync"/> does. Raises
    /// <see cref="Changed"/>.</summary>
    Task<BrainJournalAppend> AppendLinesAsync(DateOnly day, string lines, CancellationToken cancellationToken = default);

    /// <summary>Sends every open <c>[ ]</c> line of every day up to and including
    /// <paramref name="through"/> to the Inbox, one capture each linked back to its
    /// day and line, and marks each sent <c>[&gt;]</c>, changing nothing else in
    /// the file. A line already sent is never sent again. Raises
    /// <see cref="Changed"/> when it marked one.</summary>
    Task<BrainJournalSend> SendTasksToInboxAsync(DateOnly through, CancellationToken cancellationToken = default);

    /// <summary>Raised, on the writing thread, after a journal file was written.</summary>
    event Action? Changed;
}

/// <summary>
/// The end-of-day send's time (local ADR 0076 §7): "Send journal tasks to Inbox
/// at", 18:00 until the person sets another. Kept per device, like the lens.
/// </summary>
public interface IBrainJournalSchedule
{
    /// <summary>The default time: 18:00.</summary>
    static readonly TimeOnly DefaultSendAt = new(18, 0);

    /// <summary>When the day's task lines go to the Inbox.</summary>
    TimeOnly SendAt { get; }

    /// <summary>Remembers <paramref name="sendAt"/> on this device.</summary>
    void SetSendAt(TimeOnly sendAt);

    /// <summary>Raised after <see cref="SendAt"/> changed.</summary>
    event Action? Changed;
}
