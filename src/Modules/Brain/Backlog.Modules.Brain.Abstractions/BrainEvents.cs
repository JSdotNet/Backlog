using System.Globalization;
using System.Text.RegularExpressions;

namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// A conference note as the Events view reads it
/// (<c>.devbook/domain/brain/domain.md#conference-note</c>): the picker's and the
/// header's source, never a slot itself.
/// </summary>
/// <param name="Path">Its path from the Brain's root, with <c>/</c>.</param>
/// <param name="Title">Its title, as the clarify queue titles a row.</param>
/// <param name="Slug">Its <c>event</c>, else its file name without <c>.md</c>, as
/// <see cref="BrainEvents.SlugOf"/> reads it.</param>
/// <param name="Start">Its <c>start</c> as <c>YYYY-MM-DD</c>; null for none that reads.</param>
/// <param name="End">Its <c>end</c> as <c>YYYY-MM-DD</c>; null for none that reads.</param>
/// <param name="Location">Its <c>location</c>, on one line; null for none.</param>
/// <param name="Life">Its life; null for none.</param>
/// <param name="Hidden">Whether it sits under a deeper ignored folder.</param>
public sealed record BrainConference(string Path, string Title, string Slug, DateOnly? Start, DateOnly? End, string? Location, string? Life, bool Hidden);

/// <summary>One image of a session's <c>## Slide photos</c> section.</summary>
/// <param name="Alt">Its alt text, what the placeholder reads.</param>
/// <param name="Target">Its target as written, relative to the session note.</param>
public sealed record BrainSlidePhoto(string Alt, string Target);

/// <summary>Whether a slot reads <i>Watch later</i>, <i>Notes</i> or <i>No notes</i>.</summary>
public enum BrainSessionPill
{
    /// <summary>Its <c>status</c> is <c>watch-later</c>.</summary>
    WatchLater,

    /// <summary>Its <c>## Notes</c> section holds a line with words.</summary>
    Notes,

    /// <summary>Neither.</summary>
    NoNotes,
}

/// <summary>The chips over the slots.</summary>
public enum BrainSessionChip
{
    /// <summary>Every session.</summary>
    All,

    /// <summary>The sessions with notes.</summary>
    WithNotes,

    /// <summary>The sessions to watch later.</summary>
    WatchLater,
}

/// <summary>
/// A conference session as the Events view shows it
/// (<c>.devbook/domain/brain/domain.md#conference-session</c>). Everything here is
/// read from the note; nothing is kept anywhere else.
/// </summary>
/// <param name="Path">Its path from the Brain's root, with <c>/</c>.</param>
/// <param name="Title">Its title, as the clarify queue titles a row.</param>
/// <param name="Event">The slug its <c>event</c> names (<see cref="BrainEvents.SlugOf"/>); null for none.</param>
/// <param name="Date">Its <c>date</c> as <c>YYYY-MM-DD</c>; null for none that reads.</param>
/// <param name="Time">Its <c>time</c> as <c>HH:MM</c>; null for none that reads.</param>
/// <param name="Room">Its <c>room</c>; null for none.</param>
/// <param name="Speaker">Its <c>speaker</c>; null for none.</param>
/// <param name="WatchLater">Whether its <c>status</c> is <c>watch-later</c>.</param>
/// <param name="Life">Its life; null for none.</param>
/// <param name="Hidden">Whether it sits under a deeper ignored folder.</param>
/// <param name="Notes">Its <c>## Notes</c> section as written, without the blank
/// lines around it; empty for none.</param>
/// <param name="Photos">The images of its <c>## Slide photos</c> section, in order.</param>
/// <param name="Recording">The first link of its <c>## Slides and links</c> section
/// whose text starts with <i>Recording</i>, when it is an http(s) URL; else null.</param>
/// <param name="SessionPage">The link there named <i>Session page</i>, when it is an
/// http(s) URL; else null.</param>
public sealed record BrainConferenceSession(
    string Path,
    string Title,
    string? Event,
    DateOnly? Date,
    TimeOnly? Time,
    string? Room,
    string? Speaker,
    bool WatchLater,
    string? Life,
    bool Hidden,
    string Notes,
    IReadOnlyList<BrainSlidePhoto> Photos,
    string? Recording,
    string? SessionPage)
{
    /// <summary>Whether its <c>## Notes</c> section holds a line with words.</summary>
    public bool WithNotes => BrainEvents.HasWords(Notes);

    /// <summary>Its slot's pill.</summary>
    public BrainSessionPill Pill => WatchLater ? BrainSessionPill.WatchLater : WithNotes ? BrainSessionPill.Notes : BrainSessionPill.NoNotes;

    /// <summary>Its time as the slot shows it, <c>09:00</c>; empty for none.</summary>
    public string TimeText => Time?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty;
}

/// <summary>What the Events view reads in one go.</summary>
public sealed record BrainEventsRead(IReadOnlyList<BrainConference> Conferences, IReadOnlyList<BrainConferenceSession> Sessions)
{
    /// <summary>Nothing: a Brain that is not set up.</summary>
    public static BrainEventsRead Empty { get; } = new([], []);
}

/// <summary>
/// One event of the picker: one slug, the conference note carrying it and every
/// session naming it — or, with <see cref="Slug"/> null, the sessions naming none.
/// </summary>
/// <param name="Slug">The slug; null for <see cref="BrainEvents.NoEvent"/>.</param>
/// <param name="Title">The conference note's title, else the slug, else <see cref="BrainEvents.NoEvent"/>.</param>
/// <param name="Conference">The conference note carrying the slug; null for none.</param>
/// <param name="Sessions">Its sessions, in no order.</param>
/// <param name="Start">The conference note's <c>start</c>, else the first session date.</param>
/// <param name="End">The conference note's <c>end</c>, else the last session date.</param>
public sealed record BrainEvent(string? Slug, string Title, BrainConference? Conference, IReadOnlyList<BrainConferenceSession> Sessions, DateOnly? Start, DateOnly? End)
{
    /// <summary>The picker's value: the slug, empty for no event.</summary>
    public string Key => Slug ?? string.Empty;

    /// <summary>The picker's text: <c>Techorama 2026 · 26–28 Oct 2026</c>, or the
    /// title alone without a date.</summary>
    public string Label => BrainEvents.DateRange(Start, End) is { } range ? $"{Title} · {range}" : Title;
}

/// <summary>One day of the slots; <see cref="Date"/> null for the undated ones.</summary>
public sealed record BrainSessionDay(DateOnly? Date, IReadOnlyList<BrainConferenceSession> Sessions)
{
    /// <summary>Its heading: <c>Monday 26 October 2026</c>, or <c>No date</c>.</summary>
    public string Name => BrainMeetings.LongDate(Date);
}

/// <summary>
/// The pure rules of the Events view (<c>.devbook/domain/brain/features.md#events</c>):
/// reading a conference note and a session, gathering events by slug, the date range
/// and days attended, the days and their order, the chips, a session's sections and
/// links, and where a slide photo's path leads. The adapter that finds the files is
/// <see cref="IBrainEvents"/>'s; nothing here writes.
/// </summary>
public static partial class BrainEvents
{
    /// <summary>The note <c>type</c> a session carries.</summary>
    public const string NoteType = "conference-session";

    /// <summary>The note <c>type</c> a conference note carries.</summary>
    public const string ConferenceType = "conference";

    /// <summary>The event of the sessions naming none.</summary>
    public const string NoEvent = "No event";

    /// <summary>The <c>status</c> of a session still to watch.</summary>
    public const string WatchLaterStatus = "watch-later";

    /// <summary>The section a session's notes sit under.</summary>
    public const string NotesSection = "Notes";

    /// <summary>The section a session's slide images sit under.</summary>
    public const string PhotosSection = "Slide photos";

    /// <summary>The section a session's links sit under.</summary>
    public const string LinksSection = "Slides and links";

    /// <summary>The text the Recording link starts with.</summary>
    public const string RecordingText = "Recording";

    /// <summary>The text the Session page link reads.</summary>
    public const string SessionPageText = "Session page";

    /// <summary>A slug as every match reads it: trimmed, lower case; null for none.</summary>
    public static string? SlugOf(string? value) =>
        BrainNoteText.TitleOf(value)?.ToLowerInvariant();

    /// <summary>The conference note <paramref name="text"/> is, or null when its
    /// top block does not name <c>type: conference</c>.</summary>
    public static BrainConference? ParseConference(string path, string text, bool hidden = false, IReadOnlyList<BrainLensFolder>? lens = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(text);

        var note = BrainInboxNotes.Read(path.Replace('\\', '/'), text, DateOnly.MinValue);
        if (!HasType(note, ConferenceType)) return null;

        var slug = SlugOf(Value(note, "event")) ?? SlugOf(System.IO.Path.GetFileNameWithoutExtension(note.Path)) ?? note.Path;
        return new BrainConference(
            note.Path,
            note.Title,
            slug,
            DateOf(Value(note, "start")),
            DateOf(Value(note, "end")),
            BrainNoteText.TitleOf(Value(note, "location")),
            BrainLife.Of(Value(note, BrainLife.Field), note.Path, lens),
            hidden);
    }

    /// <summary>The session <paramref name="text"/> is, or null when its top block
    /// does not name <c>type: conference-session</c>.</summary>
    public static BrainConferenceSession? ParseSession(string path, string text, bool hidden = false, IReadOnlyList<BrainLensFolder>? lens = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(text);

        var note = BrainInboxNotes.Read(path.Replace('\\', '/'), text, DateOnly.MinValue);
        if (!HasType(note, NoteType)) return null;

        var links = Links(Section(note.Words, LinksSection));
        return new BrainConferenceSession(
            note.Path,
            note.Title,
            SlugOf(Value(note, "event")),
            DateOf(Value(note, "date")),
            TimeOf(Value(note, "time")),
            BrainNoteText.TitleOf(Value(note, "room")),
            BrainNoteText.TitleOf(Value(note, "speaker")),
            string.Equals(Value(note, "status")?.Trim(), WatchLaterStatus, StringComparison.OrdinalIgnoreCase),
            BrainLife.Of(Value(note, BrainLife.Field), note.Path, lens),
            hidden,
            Trimmed(Section(note.Words, NotesSection)),
            Photos(Section(note.Words, PhotosSection)),
            links.FirstOrDefault(link => link.Text.StartsWith(RecordingText, StringComparison.OrdinalIgnoreCase)).Url is { } recording ? WebLink(recording) : null,
            links.FirstOrDefault(link => string.Equals(link.Text, SessionPageText, StringComparison.OrdinalIgnoreCase)).Url is { } page ? WebLink(page) : null);
    }

    /// <summary>Whether <paramref name="text"/> holds a line with words: a letter or a digit.</summary>
    public static bool HasWords(string? text) => text?.Any(char.IsLetterOrDigit) == true;

    /// <summary>
    /// The events of <paramref name="conferences"/> and <paramref name="sessions"/>:
    /// one per slug, the conference note carrying it and the sessions naming it; a
    /// slug no conference note carries named by itself and dated by its sessions;
    /// newest first by start, the undated after, and <see cref="NoEvent"/> last.
    /// </summary>
    public static IReadOnlyList<BrainEvent> Events(IEnumerable<BrainConference> conferences, IEnumerable<BrainConferenceSession> sessions)
    {
        ArgumentNullException.ThrowIfNull(conferences);
        ArgumentNullException.ThrowIfNull(sessions);

        var bySlug = sessions.ToLookup(session => session.Event, StringComparer.Ordinal);
        var carried = conferences
            .GroupBy(conference => conference.Slug, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.OrderBy(conference => conference.Path, StringComparer.OrdinalIgnoreCase).First(), StringComparer.Ordinal);

        var slugs = carried.Keys.Concat(bySlug.Select(group => group.Key).OfType<string>()).Distinct(StringComparer.Ordinal);
        var events = slugs.Select(slug =>
        {
            var conference = carried.GetValueOrDefault(slug);
            IReadOnlyList<BrainConferenceSession> own = [.. bySlug[slug]];
            var (start, end) = Span(conference, own);
            return new BrainEvent(slug, conference?.Title ?? slug, conference, own, start, end);
        });

        var ordered = events
            .OrderBy(e => e.Start is null)
            .ThenByDescending(e => e.Start)
            .ThenByDescending(e => e.End)
            .ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        IReadOnlyList<BrainConferenceSession> none = [.. bySlug[null]];
        if (none.Count > 0)
        {
            var (start, end) = Span(null, none);
            ordered.Add(new BrainEvent(null, NoEvent, null, none, start, end));
        }

        return ordered;
    }

    private static (DateOnly? Start, DateOnly? End) Span(BrainConference? conference, IReadOnlyList<BrainConferenceSession> sessions)
    {
        var dates = sessions.Select(session => session.Date).OfType<DateOnly>().ToList();
        DateOnly? first = dates.Count > 0 ? dates.Min() : null;
        DateOnly? last = dates.Count > 0 ? dates.Max() : null;

        var start = conference?.Start ?? first;
        var end = conference?.End ?? (conference?.Start is { } from && last is { } to && to > from ? to : conference?.Start ?? last);
        return (start, end ?? start);
    }

    /// <summary>
    /// A date range as the picker spells it: <c>26–28 Oct 2026</c> within a month,
    /// <c>30 Oct – 2 Nov 2026</c> across months, <c>30 Dec 2026 – 2 Jan 2027</c>
    /// across years, <c>26 Oct 2026</c> for one day; null without a start.
    /// </summary>
    public static string? DateRange(DateOnly? start, DateOnly? end)
    {
        if (start is not { } from) return null;

        var to = end is { } last && last > from ? last : from;
        if (to == from) return from.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
        if (from.Year != to.Year) return $"{from.ToString("d MMM yyyy", CultureInfo.InvariantCulture)} – {to.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";
        if (from.Month != to.Month) return $"{from.ToString("d MMM", CultureInfo.InvariantCulture)} – {to.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";
        return $"{from.Day.ToString(CultureInfo.InvariantCulture)}–{to.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";
    }

    /// <summary>
    /// The days that hold one of <paramref name="sessions"/>, as the header spells
    /// them: <c>26, 27 Oct 2026</c>; across months <c>31 Oct, 1 Nov 2026</c>, and
    /// across years <c>31 Dec 2026, 1 Jan 2027</c>. Null when none is dated.
    /// </summary>
    public static string? DaysAttended(IEnumerable<BrainConferenceSession> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);

        var days = sessions.Select(session => session.Date).OfType<DateOnly>().Distinct().Order().ToList();
        if (days.Count == 0) return null;

        var years = days.GroupBy(day => day.Year).Select(year =>
            string.Join(", ", year.GroupBy(day => day.Month).Select(month =>
                string.Join(", ", month.Select(day => day.Day.ToString(CultureInfo.InvariantCulture)))
                + " " + month.First().ToString("MMM", CultureInfo.InvariantCulture)))
            + " " + year.Key.ToString(CultureInfo.InvariantCulture));
        return string.Join(", ", years);
    }

    /// <summary>The header's second line: <c>location · days attended</c>, either
    /// part left out when it has none; null when neither has.</summary>
    public static string? Where(BrainEvent selected, IEnumerable<BrainConferenceSession> sessions)
    {
        ArgumentNullException.ThrowIfNull(selected);

        var parts = new[] { selected.Conference?.Location, DaysAttended(sessions) }.OfType<string>().ToList();
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    /// <summary>Whether <paramref name="session"/> is among the slots <paramref name="chip"/> keeps.</summary>
    public static bool Matches(BrainConferenceSession session, BrainSessionChip chip)
    {
        ArgumentNullException.ThrowIfNull(session);

        return chip switch
        {
            BrainSessionChip.WithNotes => session.WithNotes,
            BrainSessionChip.WatchLater => session.WatchLater,
            _ => true,
        };
    }

    /// <summary>
    /// <paramref name="sessions"/> by <c>date</c>, the days in date order and the
    /// undated last; within a day by <c>time</c>, one without a readable time last,
    /// then by title.
    /// </summary>
    public static IReadOnlyList<BrainSessionDay> Days(IEnumerable<BrainConferenceSession> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);

        return [.. sessions
            .GroupBy(session => session.Date)
            .OrderBy(day => day.Key is null)
            .ThenBy(day => day.Key)
            .Select(day => new BrainSessionDay(day.Key, [.. day
                .OrderBy(session => session.Time is null)
                .ThenBy(session => session.Time)
                .ThenBy(session => session.Title, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(session => session.Path, StringComparer.OrdinalIgnoreCase)]))];
    }

    /// <summary>What a pill reads.</summary>
    public static string PillLabel(BrainSessionPill pill) => pill switch
    {
        BrainSessionPill.WatchLater => "Watch later",
        BrainSessionPill.Notes => "Notes",
        _ => "No notes",
    };

    /// <summary>What a chip reads.</summary>
    public static string ChipLabel(BrainSessionChip chip) => chip switch
    {
        BrainSessionChip.WithNotes => "With notes",
        BrainSessionChip.WatchLater => "Watch later",
        _ => "All",
    };

    /// <summary>The selected session's first line: <c>Monday 26 October 2026 · 09:00 · Zaal 1</c>,
    /// each part left out when the session has none — <c>09:00 · Zaal 1</c> undated.</summary>
    public static string When(BrainConferenceSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return string.Join(" · ", new[] { session.Date is null ? null : BrainMeetings.LongDate(session.Date), session.Time is null ? null : session.TimeText, session.Room }.OfType<string>());
    }

    /// <summary>
    /// The path, from the Brain's root, of the image <paramref name="target"/> names
    /// relative to the session note at <paramref name="sessionPath"/>; null for a
    /// URL, a rooted path, or one that leaves the Brain.
    /// </summary>
    public static string? PhotoPath(string sessionPath, string target)
    {
        ArgumentNullException.ThrowIfNull(sessionPath);
        if (string.IsNullOrWhiteSpace(target)) return null;

        string written;
        try
        {
            written = Uri.UnescapeDataString(target.Trim());
        }
        catch (UriFormatException)
        {
            return null;
        }

        if (written.Contains(':', StringComparison.Ordinal) || written.StartsWith('/') || written.StartsWith('\\') || written.Any(char.IsControl)) return null;

        var segments = sessionPath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).SkipLast(1).ToList();
        foreach (var segment in written.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".") continue;
            if (segment == "..")
            {
                if (segments.Count == 0) return null;
                segments.RemoveAt(segments.Count - 1);
                continue;
            }

            segments.Add(segment);
        }

        return segments.Count == 0 ? null : string.Join('/', segments);
    }

    /// <summary>The section of <paramref name="words"/> under the <c>##</c> heading
    /// <paramref name="name"/>, up to the next heading of level one or two outside a
    /// fence; empty without one.</summary>
    public static IReadOnlyList<string> Section(IReadOnlyList<string> words, string name)
    {
        ArgumentNullException.ThrowIfNull(words);

        var lines = new List<string>();
        var inside = false;
        var fenced = false;
        foreach (var line in words)
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                fenced = !fenced;
            }
            else if (!fenced && SectionHeading().Match(line) is { Success: true } heading && heading.Groups["level"].Value.Length <= 2)
            {
                if (inside) break;
                inside = heading.Groups["level"].Value.Length == 2 && string.Equals(heading.Groups["name"].Value.Trim().TrimEnd('#').Trim(), name, StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (inside) lines.Add(line);
        }

        return lines;
    }

    private static string Trimmed(IReadOnlyList<string> lines)
    {
        var first = 0;
        var last = lines.Count - 1;
        while (first <= last && string.IsNullOrWhiteSpace(lines[first])) first++;
        while (last >= first && string.IsNullOrWhiteSpace(lines[last])) last--;
        return first > last ? string.Empty : string.Join('\n', lines.Skip(first).Take(last - first + 1));
    }

    private static IReadOnlyList<BrainSlidePhoto> Photos(IReadOnlyList<string> lines) =>
        [.. lines.SelectMany(line => ImageLink().Matches(line))
            .Select(match => new BrainSlidePhoto(match.Groups["alt"].Value.Trim(), Target(match.Groups["target"].Value)))];

    private static IReadOnlyList<(string Text, string Url)> Links(IReadOnlyList<string> lines) =>
        [.. lines.SelectMany(line => TextLink().Matches(line))
            .Select(match => (match.Groups["text"].Value.Trim(), Target(match.Groups["target"].Value)))];

    /// <summary>A link's target without the angle brackets or the title around it.</summary>
    private static string Target(string written)
    {
        var target = written.Trim();
        if (target.StartsWith('<') && target.IndexOf('>', StringComparison.Ordinal) is var close and > 0) return target[1..close];

        var space = target.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 ? target[..space] : target;
    }

    /// <summary><paramref name="url"/> when it is an absolute http(s) URL; else null.</summary>
    public static string? WebLink(string? url) =>
        Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) && BrainNoteText.IsWebLink(uri) ? uri.AbsoluteUri : null;

    private static bool HasType(BrainInboxNote note, string type) =>
        (note.Properties.FirstOrDefault(p => string.Equals(p.Key, "type", StringComparison.OrdinalIgnoreCase))?.Values ?? [])
            .Any(value => string.Equals(value.Trim(), type, StringComparison.OrdinalIgnoreCase));

    private static string? Value(BrainInboxNote note, string key) =>
        note.Properties.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase))?.Values.FirstOrDefault();

    private static DateOnly? DateOf(string? written) =>
        written is not null && DateOnly.TryParseExact(written.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static TimeOnly? TimeOf(string? written) =>
        written is not null && TimeOnly.TryParseExact(written.Trim().Trim('"', '\''), ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

    [GeneratedRegex(@"^(?<level>#{1,6})\s+(?<name>.*)$")]
    private static partial Regex SectionHeading();

    [GeneratedRegex(@"!\[(?<alt>[^\]]*)\]\((?<target>[^)]*)\)")]
    private static partial Regex ImageLink();

    [GeneratedRegex(@"(?<!!)\[(?<text>[^\]]+)\]\((?<target>[^)]*)\)")]
    private static partial Regex TextLink();
}
