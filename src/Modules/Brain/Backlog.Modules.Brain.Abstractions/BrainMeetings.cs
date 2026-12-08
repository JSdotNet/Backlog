using System.Globalization;

namespace Backlog.Modules.Brain.Abstractions;

/// <summary>Where a meeting note is (<c>.devbook/domain/brain/domain.md#meeting-note</c>):
/// waiting in the inbox area, or filed anywhere else.</summary>
public enum BrainMeetingState
{
    /// <summary>In the inbox area, its subfolders included.</summary>
    ToProcess,

    /// <summary>Filed anywhere outside the inbox area.</summary>
    Processed,
}

/// <summary>What an action line of a meeting is, as the Meetings view tags it.</summary>
public enum BrainMeetingActionTag
{
    /// <summary>A task its <c>tasks</c> lists.</summary>
    Task,

    /// <summary>An action line the clarify queue finds, not yet a task.</summary>
    Open,

    /// <summary>A ticked <c>- [x]</c> item.</summary>
    Done,
}

/// <summary>One row under a meeting's <b>Action lines</b>.</summary>
/// <param name="Text">The line as a task title, or the task id for a
/// <see cref="BrainMeetingActionTag.Task"/>.</param>
/// <param name="Tag">What the row is.</param>
public sealed record BrainMeetingAction(string Text, BrainMeetingActionTag Tag);

/// <summary>
/// A meeting note as the Meetings view shows it
/// (<c>.devbook/domain/brain/features.md#meetings</c>). Everything here is read from
/// the note; nothing is kept anywhere else.
/// </summary>
/// <param name="Path">Its path from the Brain's root, with <c>/</c>.</param>
/// <param name="Title">Its title, as the clarify queue titles a row
/// (<see cref="BrainInboxNotes.Read"/>).</param>
/// <param name="Date">Its <c>date</c> field read as <c>YYYY-MM-DD</c>; null when it
/// has none that reads.</param>
/// <param name="Customer">Its <c>customer</c>, on one line; null for none.</param>
/// <param name="Attendees">Its <c>attendees</c>, in the order written.</param>
/// <param name="Tasks">Its <c>tasks</c>: the ids of the tasks made from it.</param>
/// <param name="Life">Its life (<see cref="BrainLife"/>); null for none.</param>
/// <param name="State">To process or Processed.</param>
/// <param name="Hidden">Whether it sits under a deeper folder <c>CONVENTIONS.md</c>
/// lists under <c>Ignore</c>, such as <c>archive/processed</c>: shown only under
/// <b>Show hidden</b>.</param>
/// <param name="OpenLines">Its action lines, as the clarify queue finds them
/// (<see cref="BrainInboxNotes.ActionLines"/>).</param>
/// <param name="DoneLines">Its ticked items (<see cref="BrainInboxNotes.TickedLines"/>).</param>
public sealed record BrainMeeting(
    string Path,
    string Title,
    DateOnly? Date,
    string? Customer,
    IReadOnlyList<string> Attendees,
    IReadOnlyList<string> Tasks,
    string? Life,
    BrainMeetingState State,
    bool Hidden,
    IReadOnlyList<string> OpenLines,
    IReadOnlyList<string> DoneLines)
{
    /// <summary>The row's actions pill: <c>N filed</c> when <c>tasks</c> lists any,
    /// else <c>N open</c> for its action lines, else null for no pill.</summary>
    public string? ActionsPill =>
        Tasks.Count > 0 ? $"{Tasks.Count} filed"
        : OpenLines.Count > 0 ? $"{OpenLines.Count} open"
        : null;

    /// <summary>Its rows under <b>Action lines</b>: each task, then each ticked item,
    /// when <c>tasks</c> lists any; otherwise each open action line, then each
    /// ticked item.</summary>
    public IReadOnlyList<BrainMeetingAction> Actions =>
        [
            .. Tasks.Count > 0
                ? Tasks.Select(task => new BrainMeetingAction(task, BrainMeetingActionTag.Task))
                : OpenLines.Select(line => new BrainMeetingAction(line, BrainMeetingActionTag.Open)),
            .. DoneLines.Select(line => new BrainMeetingAction(line, BrainMeetingActionTag.Done)),
        ];
}

/// <summary>A customer on the Meetings view's Customer list.</summary>
/// <param name="Key">The customer as every grouping and count reads it
/// (<see cref="BrainMeetings.CustomerKey"/>).</param>
/// <param name="Label">The spelling most of its notes use.</param>
/// <param name="Count">How many of the meetings handed in name it.</param>
public sealed record BrainMeetingCustomer(string Key, string Label, int Count);

/// <summary>One week of the Last 12 weeks strip, Monday to Sunday.</summary>
/// <param name="Start">Its Monday.</param>
/// <param name="Count">How many meetings are dated in it.</param>
/// <param name="Current">Whether it is the current week.</param>
public sealed record BrainMeetingWeek(DateOnly Start, int Count, bool Current);

/// <summary>One month of the list, newest first; <see cref="Month"/> null for the
/// notes with no readable <c>date</c>.</summary>
public sealed record BrainMeetingMonth(DateOnly? Month, IReadOnlyList<BrainMeeting> Meetings)
{
    /// <summary>Its heading: <c>December 2026</c>, or <c>No date</c>.</summary>
    public string Name => Month is { } month ? month.ToString("MMMM yyyy", CultureInfo.InvariantCulture) : BrainMeetings.NoDate;
}

/// <summary>A meeting to add: what <b>New meeting</b> asks for.</summary>
/// <param name="Title">Its title: the note's heading.</param>
/// <param name="Date">Its date, which also names the file.</param>
/// <param name="Customer">Its customer, naming the inbox subfolder it lands in;
/// null or blank for none.</param>
/// <param name="Life"><c>work</c> or <c>personal</c>; anything else is work.</param>
public sealed record BrainMeetingDraft(string Title, DateOnly Date, string? Customer, string? Life);

/// <summary>
/// The pure rules of the Meetings view (<c>.devbook/domain/brain/features.md#meetings</c>):
/// reading a meeting note, the customer a note names, the weeks of the strip, the
/// months of the list, and the text <b>New meeting</b> writes. The adapter that
/// finds and writes the files is <see cref="IBrainMeetings"/>'s.
/// </summary>
public static class BrainMeetings
{
    /// <summary>The note <c>type</c> a meeting note carries.</summary>
    public const string NoteType = "meeting-note";

    /// <summary>The heading of the notes with no readable <c>date</c>.</summary>
    public const string NoDate = "No date";

    /// <summary>A meeting's date as the views spell it out — <c>Thursday 3 December
    /// 2026</c> — or <see cref="NoDate"/> without one.</summary>
    public static string LongDate(DateOnly? date) =>
        date?.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture) ?? NoDate;

    /// <summary>How many weeks the strip shows, the current one last.</summary>
    public const int StripWeeks = 12;

    /// <summary>
    /// The meeting <paramref name="text"/> is, at <paramref name="path"/>, or null
    /// when its top <c>meta</c> block does not name <c>type: meeting-note</c>, alone
    /// or in a list. Title, words and action lines are the clarify queue's reading
    /// (<see cref="BrainInboxNotes.Read"/>).
    /// </summary>
    public static BrainMeeting? Parse(string path, string text, BrainMeetingState state, bool hidden = false, IReadOnlyList<BrainLensFolder>? lens = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(text);

        var note = BrainInboxNotes.Read(path.Replace('\\', '/'), text, DateOnly.MinValue);
        IReadOnlyList<string> Values(string key) =>
            note.Properties.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase))?.Values ?? [];

        if (!Values("type").Any(type => string.Equals(type.Trim(), NoteType, StringComparison.OrdinalIgnoreCase))) return null;

        DateOnly? date = Values("date").FirstOrDefault() is { } written
            && DateOnly.TryParseExact(written.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;

        return new BrainMeeting(
            note.Path,
            note.Title,
            date,
            BrainNoteText.TitleOf(Values("customer").FirstOrDefault()),
            [.. Values("attendees").Select(BrainNoteText.TitleOf).OfType<string>()],
            [.. Values("tasks").Select(BrainNoteText.TitleOf).OfType<string>()],
            BrainLife.Of(Values(BrainLife.Field).FirstOrDefault(), note.Path, lens),
            state,
            hidden,
            [.. note.ActionLines.Select(line => line.Text)],
            BrainInboxNotes.TickedLines(note.Words));
    }

    /// <summary>The customer as every grouping and count reads it: one line, runs
    /// of spaces made one, lower case — so <c>Amsterdam</c> and <c>amsterdam </c>
    /// are one customer. Null for none.</summary>
    public static string? CustomerKey(string? customer) => BrainNoteText.NameKey(customer);

    /// <summary>
    /// The customers <paramref name="meetings"/> name, in alphabetical order, each
    /// with how many of them name it and labelled by the spelling most of them use
    /// (the first in ordinal order on a tie). The notes with no customer are not
    /// among them.
    /// </summary>
    public static IReadOnlyList<BrainMeetingCustomer> Customers(IEnumerable<BrainMeeting> meetings)
    {
        ArgumentNullException.ThrowIfNull(meetings);

        return [.. meetings
            .Where(meeting => CustomerKey(meeting.Customer) is not null)
            .GroupBy(meeting => CustomerKey(meeting.Customer)!, StringComparer.Ordinal)
            .Select(group => new BrainMeetingCustomer(
                group.Key,
                group.GroupBy(meeting => meeting.Customer!, StringComparer.Ordinal)
                    .OrderByDescending(spelling => spelling.Count())
                    .ThenBy(spelling => spelling.Key, StringComparer.Ordinal)
                    .First().Key,
                group.Count()))
            .OrderBy(customer => customer.Label, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The Monday of the week <paramref name="day"/> falls in.</summary>
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>
    /// The strip: <see cref="StripWeeks"/> weeks, Monday to Sunday, oldest first and
    /// ending with the week <paramref name="today"/> is in, each counting the
    /// <paramref name="meetings"/> dated in it. A meeting with no date is in none.
    /// </summary>
    public static IReadOnlyList<BrainMeetingWeek> Weeks(IEnumerable<BrainMeeting> meetings, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(meetings);

        var current = WeekStart(today);
        var counts = meetings
            .Where(meeting => meeting.Date is not null)
            .GroupBy(meeting => WeekStart(meeting.Date!.Value))
            .ToDictionary(group => group.Key, group => group.Count());

        return [.. Enumerable.Range(0, StripWeeks)
            .Select(index => current.AddDays(-7 * (StripWeeks - 1 - index)))
            .Select(start => new BrainMeetingWeek(start, counts.GetValueOrDefault(start), start == current))];
    }

    /// <summary>
    /// <paramref name="meetings"/> grouped by the month of their <c>date</c>, newest
    /// month first and newest meeting first in each, then those with no readable
    /// <c>date</c> last, under <see cref="NoDate"/>.
    /// </summary>
    public static IReadOnlyList<BrainMeetingMonth> Months(IEnumerable<BrainMeeting> meetings)
    {
        ArgumentNullException.ThrowIfNull(meetings);

        var list = meetings.ToList();
        var dated = list
            .Where(meeting => meeting.Date is not null)
            .GroupBy(meeting => new DateOnly(meeting.Date!.Value.Year, meeting.Date.Value.Month, 1))
            .OrderByDescending(group => group.Key)
            .Select(group => new BrainMeetingMonth(group.Key, [.. group
                .OrderByDescending(meeting => meeting.Date)
                .ThenBy(meeting => meeting.Path, StringComparer.OrdinalIgnoreCase)]));

        var months = dated.ToList();
        var undated = list.Where(meeting => meeting.Date is null).OrderBy(meeting => meeting.Path, StringComparer.OrdinalIgnoreCase).ToList();
        if (undated.Count > 0) months.Add(new BrainMeetingMonth(null, undated));
        return months;
    }

    /// <summary>A person's initials: the first letter of their first and last
    /// word, upper case — <c>Anna de Vries</c> is <c>AV</c>; one letter for one word.</summary>
    public static string Initials(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var words = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(word => char.IsLetterOrDigit(word[0]))
            .ToList();
        if (words.Count == 0) return "?";

        var first = char.ToUpper(words[0][0], CultureInfo.CurrentCulture).ToString();
        return words.Count == 1 ? first : first + char.ToUpper(words[^1][0], CultureInfo.CurrentCulture);
    }

    /// <summary>The file <b>New meeting</b> names a meeting on <paramref name="date"/>:
    /// <c>meeting YYYY-MM-DD.md</c>.</summary>
    public static string FileName(DateOnly date) => $"meeting {date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.md";

    /// <summary>The inbox subfolder a meeting for <paramref name="customer"/> is
    /// written into — the customer's slug (<see cref="BrainNoteText.FileStemFor"/>)
    /// — or null without a customer.</summary>
    public static string? CustomerFolder(string? customer) =>
        BrainNoteText.TitleOf(customer) is { } named ? BrainNoteText.FileStemFor(named) : null;

    /// <summary>
    /// A new meeting note from <paramref name="template"/> — the Brain's
    /// <c>_templates/meeting-note.md</c> — or <paramref name="shipped"/> when it has
    /// none or it cannot be written into: its heading reading the title, and its
    /// <c>type</c>, <c>date</c>, <c>customer</c> and <c>life</c> set from the draft.
    /// The template's sections stay, for the person to fill.
    /// </summary>
    public static BrainFieldEdit Compose(BrainMeetingDraft draft, string? template, string shipped)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentException.ThrowIfNullOrWhiteSpace(shipped);
        if (BrainNoteText.TitleOf(draft.Title) is null) return new BrainFieldEdit(null, "A meeting needs a title.");

        var fromTemplate = string.IsNullOrWhiteSpace(template) ? null : ComposeFrom(draft, template);
        return fromTemplate is { Edited: true } ? fromTemplate : ComposeFrom(draft, shipped);
    }

    private static BrainFieldEdit ComposeFrom(BrainMeetingDraft draft, string template)
    {
        var edit = BrainNoteLinks.SetTitle(template, draft.Title);
        foreach (var (key, value) in new (string, string?)[]
                 {
                     ("type", NoteType),
                     ("date", draft.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                     ("customer", BrainNoteText.TitleOf(draft.Customer)),
                     (BrainLife.Field, BrainLife.Parse(draft.Life) ?? BrainLife.Work),
                 })
        {
            if (edit.Text is not { } text) return edit;
            edit = BrainNoteLinks.SetField(text, key, value);
        }

        return edit;
    }
}
