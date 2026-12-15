using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

using Backlog.SharedKernel.Metadata;

namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// One note in the Brain's inbox area as the clarify queue lists it
/// (<c>.devbook/domain/brain/features.md#clarify-queue</c>, local ADR 0054 and
/// ADR 0076 §5): what it is called, what kind it is, when it is from, whose life it
/// belongs to, where tend-brain suggested filing it, and the lines in it that read
/// as actions.
/// </summary>
/// <param name="Path">Its path from the Brain's root, with <c>/</c>.</param>
/// <param name="Title">Its title heading, else its first line with words — never its file name.</param>
/// <param name="Type">Its <c>type</c> field; null when it names none.</param>
/// <param name="Date">Its <c>date</c> field, else a date in its file name, else the day it was last written.</param>
/// <param name="Life">Its life (<see cref="BrainLife.Of(string, string, IReadOnlyList{BrainLensFolder})"/>); null for none.</param>
/// <param name="Suggested">The home tend-brain suggested, its <c>suggested</c> field, without slashes at either end; null for none.</param>
/// <param name="Properties">Its top <c>meta</c> block's fields, in the block's order.</param>
/// <param name="Words">Its lines after the title and the top block, exactly as written.</param>
/// <param name="ActionLines">The lines of <see cref="Words"/> that read as actions.</param>
public sealed record BrainInboxNote(
    string Path,
    string Title,
    string? Type,
    DateOnly Date,
    string? Life,
    string? Suggested,
    IReadOnlyList<MetadataProperty> Properties,
    IReadOnlyList<string> Words,
    IReadOnlyList<BrainActionLine> ActionLines)
{
    /// <summary>The group the queue lists it under (<see cref="BrainInboxNotes.GroupOf"/>).</summary>
    public string Group => BrainInboxNotes.GroupOf(Type);

    /// <summary>What kind it is, in a word: Meeting, Capture, Highlight or its type.</summary>
    public string Kind => BrainInboxNotes.KindOf(Type);

    /// <summary>The one letter its row is marked with.</summary>
    public string Mark => Kind[..1].ToUpperInvariant();
}

/// <summary>A line of a note's words that reads as an action.</summary>
/// <param name="Index">Its index in <see cref="BrainInboxNote.Words"/>.</param>
/// <param name="Text">The action as a task title: no list marker, checkbox or closing <c>!</c>.</param>
public sealed record BrainActionLine(int Index, string Text);

/// <summary>One group of the queue: its name and its notes, oldest first.</summary>
public sealed record BrainInboxGroup(string Name, IReadOnlyList<BrainInboxNote> Notes);

/// <summary>
/// The pure rules of the clarify queue: reading a note into a
/// <see cref="BrainInboxNote"/>, finding its action lines, grouping and searching
/// the queue, and the three texts a clarify decision writes — the stamp on the
/// original, the copy filed at a home, and the lines appended to a journal day.
/// The adapter that moves files is <see cref="IBrainInbox"/>'s.
/// </summary>
public static partial class BrainInboxNotes
{
    /// <summary>The field tend-brain writes a choice of home into (ADR 0076 §5).</summary>
    public const string SuggestedField = "suggested";

    /// <summary>The field a processed original is stamped with (tend-brain's default).</summary>
    public const string FiledField = "filed";

    /// <summary>The field a filed copy names its processed original in.</summary>
    public const string SourceField = "source";

    /// <summary>Where a processed original goes, from the Brain's root.</summary>
    public const string ProcessedFolder = "archive/processed";

    /// <summary>The folder journal days are kept under (ADR 0076 §7).</summary>
    public const string JournalFolder = "journal";

    /// <summary>The groups, in the order the queue lists them; any other type
    /// follows under <see cref="OtherGroup"/>.</summary>
    public static IReadOnlyList<string> GroupOrder { get; } = ["Meetings to process", "Captures", "Book highlights"];

    /// <summary>The group of a note whose type is none of the three.</summary>
    public const string OtherGroup = "Other notes";

    /// <summary>
    /// The verbs a line may start with to read as an action — English and Dutch,
    /// the two languages the person writes in. Fixed here, in the code, as the
    /// plan asked: the first word of a line, its list marker dropped, compared
    /// without case and without a closing <c>:</c> or <c>,</c>.
    /// </summary>
    public static IReadOnlySet<string> ActionVerbs { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        // English
        "add", "arrange", "ask", "buy", "call", "cancel", "check", "clean", "contact",
        "draft", "email", "finish", "fix", "follow", "get", "investigate", "order",
        "pay", "pick", "plan", "prepare", "remind", "remove", "renew", "repair", "replace",
        "reply", "research", "return", "review", "schedule", "send", "set", "share", "submit",
        "update", "write",

        // Dutch
        "afspreken", "bellen", "bestellen", "betalen", "checken", "controleren", "kopen",
        "mailen", "maken", "nakijken", "opzoeken", "plannen", "regelen", "repareren",
        "schrijven", "sluiten", "sturen", "uitzoeken", "vervangen", "voorbereiden", "vragen",
    };

    /// <summary>The group a note of <paramref name="type"/> is listed under.</summary>
    public static string GroupOf(string? type) => type?.Trim().ToLowerInvariant() switch
    {
        "meeting-note" or "meeting" => GroupOrder[0],
        null or "" or "capture" or "note" => GroupOrder[1],
        "highlight" or "book-highlight" => GroupOrder[2],
        _ => OtherGroup,
    };

    /// <summary>A note of <paramref name="type"/>'s kind, in a word.</summary>
    public static string KindOf(string? type) => type?.Trim().ToLowerInvariant() switch
    {
        "meeting-note" or "meeting" => "Meeting",
        null or "" or "capture" or "note" => "Capture",
        "highlight" or "book-highlight" => "Highlight",
        var other => char.ToUpperInvariant(other[0]) + other[1..].Replace('-', ' '),
    };

    /// <summary>
    /// Reads the note at <paramref name="path"/> whose text is
    /// <paramref name="text"/> and which was last written on
    /// <paramref name="lastWritten"/>.
    /// </summary>
    public static BrainInboxNote Read(string path, string text, DateOnly lastWritten)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(text);

        var shape = Shape(text);
        var properties = shape.Block is { } block ? MetadataReader.ReadProperties(block) : [];
        string? Field(string key) => properties.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase))?.Values.FirstOrDefault();

        var words = shape.Words;
        var title = shape.Title
            ?? words.Select(BrainPickupText.TitleFromLine).FirstOrDefault(line => line is not null)
            ?? "Untitled note";

        var suggested = Field(SuggestedField)?.Trim().Replace('\\', '/').Trim('/');

        return new BrainInboxNote(
            path,
            title,
            string.IsNullOrWhiteSpace(Field("type")) ? null : Field("type")!.Trim(),
            DateOf(Field("date"), path) ?? lastWritten,
            BrainLife.Of(Field(BrainLife.Field), path),
            string.IsNullOrWhiteSpace(suggested) ? null : suggested,
            properties,
            words,
            ActionLines(words));
    }

    /// <summary>
    /// The lines of <paramref name="words"/> that read as actions: an unchecked
    /// <c>- [ ]</c> item, a line ending in <c>!</c>, or a line whose first word is
    /// one of <see cref="ActionVerbs"/>. A ticked item, a heading, a fenced line and
    /// a blank line never do.
    /// </summary>
    public static IReadOnlyList<BrainActionLine> ActionLines(IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);

        var found = new List<BrainActionLine>();
        string? fence = null;
        for (var index = 0; index < words.Count; index++)
        {
            var line = words[index].Trim();
            if (FenceMarker().Match(line) is { Success: true } marker)
            {
                if (fence is null) fence = marker.Value;
                else if (marker.Value[0] == fence[0] && marker.Value.Length >= fence.Length) fence = null;
                continue;
            }

            if (fence is not null || line.Length == 0 || line.StartsWith('#')) continue;
            if (TickedItem().IsMatch(line)) continue;

            var action = OpenItem().IsMatch(line)
                || line.EndsWith('!')
                || StartsWithVerb(line);
            if (!action) continue;

            var text = BrainPickupText.TitleFromLine(line)?.TrimEnd('!').TrimEnd();
            if (!string.IsNullOrEmpty(text)) found.Add(new BrainActionLine(index, text));
        }

        return found;
    }

    /// <summary>
    /// The ticked <c>- [x]</c> items of <paramref name="words"/>, each as a task
    /// title — the items <see cref="ActionLines"/> passes over — outside fences, in
    /// the order written. The Meetings view lists them as done
    /// (<c>.devbook/domain/brain/features.md#meetings</c>).
    /// </summary>
    public static IReadOnlyList<string> TickedLines(IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);

        var found = new List<string>();
        string? fence = null;
        foreach (var raw in words)
        {
            var line = raw.Trim();
            if (FenceMarker().Match(line) is { Success: true } marker)
            {
                if (fence is null) fence = marker.Value;
                else if (marker.Value[0] == fence[0] && marker.Value.Length >= fence.Length) fence = null;
                continue;
            }

            if (fence is not null || !TickedItem().IsMatch(line)) continue;

            var text = BrainPickupText.TitleFromLine(line);
            if (!string.IsNullOrEmpty(text)) found.Add(text);
        }

        return found;
    }

    private static bool StartsWithVerb(string line)
    {
        var words = BrainPickupText.TitleFromLine(line);
        if (words is null) return false;

        var first = words.Split(' ', 2)[0].TrimEnd(':', ',', '.', ';');
        return ActionVerbs.Contains(first);
    }

    /// <summary>
    /// The queue's notes in its groups, in <see cref="GroupOrder"/> then
    /// <see cref="OtherGroup"/>, each oldest first and an empty group left out.
    /// </summary>
    public static IReadOnlyList<BrainInboxGroup> Group(IEnumerable<BrainInboxNote> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);

        var order = GroupOrder.Append(OtherGroup).ToList();
        return [.. notes
            .GroupBy(note => note.Group)
            .OrderBy(group => order.IndexOf(group.Key))
            .Select(group => new BrainInboxGroup(group.Key, [.. group.OrderBy(note => note.Date).ThenBy(note => note.Path, StringComparer.OrdinalIgnoreCase)]))];
    }

    /// <summary>Whether <paramref name="note"/> matches every word of
    /// <paramref name="query"/>, in its title, path, properties or words, without
    /// case. A blank query matches every note.</summary>
    public static bool Matches(BrainInboxNote note, string? query)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (string.IsNullOrWhiteSpace(query)) return true;

        var haystack = string.Join('\n', [
            note.Title,
            note.Path,
            .. note.Properties.SelectMany(p => p.Values.Prepend(p.Key)),
            .. note.Words]);
        return query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(word => haystack.Contains(word.TrimStart('#'), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>How many days old the oldest of <paramref name="notes"/> is on
    /// <paramref name="today"/>; null for none.</summary>
    public static int? OldestAgeDays(IEnumerable<BrainInboxNote> notes, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(notes);

        var dates = notes.Select(note => note.Date).ToList();
        return dates.Count == 0 ? null : Math.Max(0, today.DayNumber - dates.Min().DayNumber);
    }

    /// <summary>A row's meta line: its kind, its date and how many action lines it
    /// holds, when it holds any.</summary>
    public static string MetaLine(BrainInboxNote note)
    {
        ArgumentNullException.ThrowIfNull(note);

        var parts = new List<string> { note.Kind, note.Date.ToString("d MMM", CultureInfo.InvariantCulture) };
        if (note.ActionLines.Count > 0) parts.Add(note.ActionLines.Count == 1 ? "1 action line" : $"{note.ActionLines.Count} action lines");
        return string.Join(" · ", parts);
    }

    /// <summary>
    /// <paramref name="text"/> stamped as processed on <paramref name="day"/>:
    /// <c>filed: YYYY-MM-DD</c> as the last line of its top <c>meta</c> block, or in
    /// a new block above its words — under its title when it has one — when it has
    /// none. Every other line is kept as it was. A stamp already there is left.
    /// </summary>
    public static string Stamp(string text, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(text);

        var lines = SplitLines(text, out var ending);
        var shape = Shape(text);
        var stamp = $"{FiledField}: {day:yyyy-MM-dd}";

        if (shape.BlockClose is { } close)
        {
            for (var i = shape.BlockOpen!.Value + 1; i < close; i++)
            {
                if (KeyOf(lines[i]) is { } key && string.Equals(key, FiledField, StringComparison.OrdinalIgnoreCase)) return text;
            }

            lines.Insert(close, stamp);
            return string.Join(ending, lines);
        }

        var at = shape.TitleLine is { } titleLine ? titleLine + 1 : 0;
        string[] block = shape.TitleLine is null ? ["```meta", stamp, "```", ""] : ["", "```meta", stamp, "```"];
        lines.InsertRange(at, block);
        return string.Join(ending, lines);
    }

    /// <summary>
    /// The copy a note is filed as, the shape tend-brain writes: its title, a
    /// <c>meta</c> block holding the original's fields but <c>suggested</c> and
    /// <c>filed</c>, plus <c>source:</c> naming the processed original, a relative
    /// link to that original, then the person's words exactly as written.
    /// </summary>
    /// <param name="note">The note read with <see cref="Read"/>.</param>
    /// <param name="text">The note's whole text.</param>
    /// <param name="copyPath">Where the copy is written, from the Brain's root.</param>
    /// <param name="processedPath">Where the original goes, from the Brain's root.</param>
    public static string Copy(BrainInboxNote note, string text, string copyPath, string processedPath)
    {
        ArgumentNullException.ThrowIfNull(note);
        ArgumentNullException.ThrowIfNull(text);

        var shape = Shape(text);
        var lines = SplitLines(text, out _);
        var builder = new StringBuilder();
        builder.Append("# ").Append(note.Title).Append('\n').Append('\n');
        builder.Append("```meta\n");

        if (shape.BlockClose is { } close)
        {
            string? skipping = null;
            for (var i = shape.BlockOpen!.Value + 1; i < close; i++)
            {
                var line = lines[i];
                if (KeyOf(line) is { } key)
                {
                    skipping = key.Equals(SuggestedField, StringComparison.OrdinalIgnoreCase)
                        || key.Equals(FiledField, StringComparison.OrdinalIgnoreCase)
                        || key.Equals(SourceField, StringComparison.OrdinalIgnoreCase)
                        ? key
                        : null;
                }
                else if (skipping is not null && line.TrimStart().StartsWith('-'))
                {
                    continue;
                }

                if (skipping is null) builder.Append(line).Append('\n');
            }
        }

        // A life the folder gave is written down, since the copy leaves that folder.
        var namesLife = note.Properties.Any(p => string.Equals(p.Key, BrainLife.Field, StringComparison.OrdinalIgnoreCase));
        if (!namesLife && note.Life is { } life) builder.Append(BrainLife.Field).Append(": ").Append(life).Append('\n');

        builder.Append(SourceField).Append(": ").Append(processedPath).Append('\n');
        builder.Append("```\n\n");
        builder.Append("[Original note](").Append(RelativeLink(copyPath, processedPath)).Append(")\n\n");

        // A note titled by its first line does not say that line twice.
        var kept = shape.Title is null && note.Words.Count > 0 && BrainPickupText.TitleFromLine(note.Words[0]) == note.Title
            ? note.Words.Skip(1)
            : note.Words;
        var words = string.Join('\n', kept).Trim('\n');

        // A meeting's words go whole under Raw notes, the section the meeting
        // template keeps them in; the other sections are tend-brain's to write.
        if (words.Length > 0 && GroupOf(note.Type) == GroupOrder[0]) builder.Append("## Raw notes\n\n");
        if (words.Length > 0) builder.Append(words).Append('\n');
        return builder.ToString();
    }

    /// <summary>The journal day file for <paramref name="day"/>:
    /// <c>journal/YYYY/MM/YYYY-MM-DD.md</c> (<see cref="BrainJournalText.DayPath"/>).
    /// The day itself is the journal's to create (<see cref="IBrainJournal"/>).</summary>
    public static string JournalDayPath(DateOnly day) => BrainJournalText.DayPath(day);

    /// <summary>
    /// What a note adds to a journal day at <paramref name="time"/>: one
    /// <c>- HH:MM</c> line with its title, its life as a closing tag, and a link to
    /// the processed original, then its other words as the item's indented lines,
    /// unchanged.
    /// </summary>
    public static string JournalLines(BrainInboxNote note, TimeOnly time, string dayPath, string processedPath)
    {
        ArgumentNullException.ThrowIfNull(note);

        var builder = new StringBuilder();
        builder.Append("- ").Append(time.ToString("HH:mm", CultureInfo.InvariantCulture)).Append(' ').Append(note.Title);
        builder.Append(" ([note](").Append(RelativeLink(dayPath, processedPath)).Append("))");
        if (note.Life is { } life) builder.Append(" #").Append(life);
        builder.Append('\n');

        var skippedTitle = false;
        foreach (var line in note.Words)
        {
            if (line.Trim().Length == 0) continue;
            if (!skippedTitle && BrainPickupText.TitleFromLine(line) == note.Title)
            {
                skippedTitle = true;
                continue;
            }

            builder.Append("  ").Append(line.TrimEnd()).Append('\n');
        }

        return builder.ToString();
    }

    /// <summary>
    /// Whether the day's <paramref name="markdown"/> already holds the entry
    /// <see cref="JournalLines"/> writes for <paramref name="note"/>: a <c>- HH:MM</c>
    /// line with its title whose note link points at <paramref name="processedPath"/>.
    /// That is a Journal outcome whose append landed and whose stamp did not: the
    /// stamped original was never written, so its retry picks the same processed name,
    /// and stamps and moves the note without a second entry.
    /// </summary>
    public static bool JournalHolds(string? markdown, BrainInboxNote note, string dayPath, string processedPath)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (string.IsNullOrEmpty(markdown)) return false;

        var entry = new Regex(
            @"^- \d{1,2}:\d{2} " + Regex.Escape(note.Title) + @" \(\[note\]\(" + Regex.Escape(RelativeLink(dayPath, processedPath)) + @"\)\)",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
            TimeSpan.FromSeconds(1));

        return markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Any(entry.IsMatch);
    }

    /// <summary>The path to <paramref name="target"/> from the folder
    /// <paramref name="from"/> sits in, both from the Brain's root.</summary>
    public static string RelativeLink(string from, string target)
    {
        var fromFolder = from.Split('/')[..^1];
        var targetSegments = target.Split('/');
        var shared = 0;
        while (shared < fromFolder.Length && shared < targetSegments.Length - 1
               && string.Equals(fromFolder[shared], targetSegments[shared], StringComparison.OrdinalIgnoreCase))
        {
            shared++;
        }

        var up = Enumerable.Repeat("..", fromFolder.Length - shared);
        return string.Join('/', up.Concat(targetSegments[shared..])).Replace(" ", "%20", StringComparison.Ordinal);
    }

    /// <summary>A date the note names: its <c>date</c> field, else
    /// <c>YYYY-MM-DD</c> or <c>DD-MM-YYYY</c> in its file name.</summary>
    private static DateOnly? DateOf(string? field, string path)
    {
        if (field is not null && DateOnly.TryParseExact(field.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var named)) return named;

        var name = path.Split('/')[^1];
        if (IsoDate().Match(name) is { Success: true } iso
            && DateOnly.TryParseExact(iso.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var isoDate))
        {
            return isoDate;
        }

        if (DayFirstDate().Match(name) is { Success: true } dayFirst
            && DateOnly.TryParseExact(dayFirst.Value, "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dayFirstDate))
        {
            return dayFirstDate;
        }

        return null;
    }

    /// <summary>Where a note's title, its top block and its words are: the block is
    /// a <c>```meta</c> fence that comes first — under the title heading when the
    /// note opens with one, past blank lines — and the words are every line after
    /// both.</summary>
    private sealed record NoteShape(string? Title, int? TitleLine, int? BlockOpen, int? BlockClose, string? Block, IReadOnlyList<string> Words);

    private static NoteShape Shape(string text)
    {
        var lines = SplitLines(text, out _);
        var i = 0;
        while (i < lines.Count && lines[i].Trim().Length == 0) i++;

        string? title = null;
        int? titleLine = null;
        if (i < lines.Count && TitleHeading().Match(lines[i]) is { Success: true } heading)
        {
            title = heading.Groups[1].Value.Trim();
            titleLine = i;
            i++;
        }

        var j = i;
        while (j < lines.Count && lines[j].Trim().Length == 0) j++;

        int? open = null, close = null;
        string? block = null;
        if (j < lines.Count && MetadataFence.IsGeneratorOpener(lines[j].Trim()))
        {
            var k = j + 1;
            while (k < lines.Count && lines[k].Trim() != "```") k++;
            if (k < lines.Count)
            {
                open = j;
                close = k;
                block = string.Join('\n', lines[(j + 1)..k]);
                i = k + 1;
            }
        }

        // The note opened with its block and has its title under it.
        if (title is null && close is not null)
        {
            var t = i;
            while (t < lines.Count && lines[t].Trim().Length == 0) t++;
            if (t < lines.Count && TitleHeading().Match(lines[t]) is { Success: true } below)
            {
                title = below.Groups[1].Value.Trim();
                titleLine = t;
                i = t + 1;
            }
        }

        var words = lines[i..];
        while (words.Count > 0 && words[0].Trim().Length == 0) words.RemoveAt(0);
        while (words.Count > 0 && words[^1].Trim().Length == 0) words.RemoveAt(words.Count - 1);

        return new NoteShape(string.IsNullOrEmpty(title) ? null : title, titleLine, open, close, block, words);
    }

    private static List<string> SplitLines(string text, out string ending)
    {
        ending = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        return [.. text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')];
    }

    private static string? KeyOf(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed[0] is '#' or '-') return null;

        var colon = trimmed.IndexOf(':', StringComparison.Ordinal);
        return colon > 0 ? trimmed[..colon].Trim() : null;
    }

    [GeneratedRegex(@"^#\s+(.+)$")]
    private static partial Regex TitleHeading();

    [GeneratedRegex(@"^(`{3,}|~{3,})")]
    private static partial Regex FenceMarker();

    [GeneratedRegex(@"^([-*+]|\d+[.)])\s+\[[xX]\]")]
    private static partial Regex TickedItem();

    [GeneratedRegex(@"^([-*+]|\d+[.)])\s+\[ \]")]
    private static partial Regex OpenItem();

    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"\d{2}-\d{2}-\d{4}")]
    private static partial Regex DayFirstDate();
}
