using System.Globalization;

namespace Backlog.Modules.Brain.Abstractions;

/// <summary>
/// A person note as the People view shows it
/// (<c>.devbook/domain/brain/domain.md#person-note</c>). Everything here is read
/// from the note; nothing is kept anywhere else.
/// </summary>
/// <param name="Path">Its path from the Brain's root, with <c>/</c>.</param>
/// <param name="Name">The person's name: the note's title, as the clarify queue
/// titles a row (<see cref="BrainInboxNotes.Read"/>).</param>
/// <param name="Role">Its <c>role</c>, on one line; null for none.</param>
/// <param name="Organisation">Its <c>organisation</c>, on one line; null for none.</param>
/// <param name="Life">Its life (<see cref="BrainLife"/>); null for none.</param>
/// <param name="Hidden">Whether it sits under a deeper folder <c>CONVENTIONS.md</c>
/// lists under <c>Ignore</c>: shown only under <b>Show hidden</b>.</param>
public sealed record BrainPerson(string Path, string Name, string? Role, string? Organisation, string? Life, bool Hidden)
{
    /// <summary>The person's initials (<see cref="BrainMeetings.Initials"/>).</summary>
    public string Initials => BrainMeetings.Initials(Name);
}

/// <summary>A Brain note that links to a person note, as the Brain's database
/// holds the link.</summary>
/// <param name="PersonPath">The person note linked to.</param>
/// <param name="NotePath">The note the link is in.</param>
/// <param name="Title">That note's title, as the clarify queue titles a row.</param>
/// <param name="Life">That note's life; null for none.</param>
public sealed record BrainPersonMention(string PersonPath, string NotePath, string Title, string? Life);

/// <summary>What the People view reads in one go: the people, the meetings that
/// may name them, and the links to them.</summary>
public sealed record BrainPeopleRead(
    IReadOnlyList<BrainPerson> People,
    IReadOnlyList<BrainMeeting> Meetings,
    IReadOnlyList<BrainPersonMention> Mentions)
{
    /// <summary>Nothing: a Brain that is not set up.</summary>
    public static BrainPeopleRead Empty { get; } = new([], [], []);
}

/// <summary>One organisation's group of cards; <see cref="Key"/> null for the
/// people with no <c>organisation</c>.</summary>
/// <param name="Key">The organisation as every grouping reads it
/// (<see cref="BrainNoteText.NameKey"/>).</param>
/// <param name="Label">The spelling most of its notes use, or
/// <see cref="BrainPeople.NoOrganisation"/>.</param>
/// <param name="People">Its people, by name.</param>
public sealed record BrainOrganisation(string? Key, string Label, IReadOnlyList<BrainPerson> People);

/// <summary>A person to add: what <b>Add person</b> asks for.</summary>
/// <param name="Name">Their name: the note's heading, and its file name's slug.</param>
/// <param name="Role">Their role; null or blank for none.</param>
/// <param name="Organisation">Their organisation; null or blank for none.</param>
/// <param name="Life"><c>work</c> or <c>personal</c>; anything else is work.</param>
public sealed record BrainPersonDraft(string Name, string? Role, string? Organisation, string? Life);

/// <summary>
/// The pure rules of the People view (<c>.devbook/domain/brain/features.md#people</c>):
/// reading a person note, the search, the organisation groups, which meetings name
/// a person, the people area, and the text <b>Add person</b> writes. The adapter
/// that finds and writes the files is <see cref="IBrainPeople"/>'s.
/// </summary>
public static class BrainPeople
{
    /// <summary>The note <c>type</c> a person note carries.</summary>
    public const string NoteType = "person";

    /// <summary>The heading of the people with no <c>organisation</c>.</summary>
    public const string NoOrganisation = "No organisation";

    /// <summary>The name of the area Add person writes into.</summary>
    public const string AreaName = "People";

    /// <summary>The file in the Brain's <c>_templates</c> Add person writes from.</summary>
    public const string TemplateFileName = "person.md";

    /// <summary>The shipped fields, for a Brain with no <c>_templates/person.md</c>.
    /// Not a template Create conventions writes: the heading and the four fields alone.</summary>
    public const string ShippedTemplate = "# Name\n\n```meta\ntype: person\nrole:\norganisation:\nlife: work\n```\n";

    /// <summary>
    /// The person <paramref name="text"/> is, at <paramref name="path"/>, or null
    /// when its top <c>meta</c> block does not name <c>type: person</c>, alone or in
    /// a list. The name is the clarify queue's title (<see cref="BrainInboxNotes.Read"/>).
    /// </summary>
    public static BrainPerson? Parse(string path, string text, bool hidden = false, IReadOnlyList<BrainLensFolder>? lens = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(text);

        var note = BrainInboxNotes.Read(path.Replace('\\', '/'), text, DateOnly.MinValue);
        IReadOnlyList<string> Values(string key) =>
            note.Properties.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase))?.Values ?? [];

        if (!Values("type").Any(type => string.Equals(type.Trim(), NoteType, StringComparison.OrdinalIgnoreCase))) return null;

        return new BrainPerson(
            note.Path,
            note.Title,
            BrainNoteText.TitleOf(Values("role").FirstOrDefault()),
            BrainNoteText.TitleOf(Values("organisation").FirstOrDefault()),
            BrainLife.Of(Values(BrainLife.Field).FirstOrDefault(), note.Path, lens),
            hidden);
    }

    /// <summary>Whether <paramref name="person"/>'s name, organisation or role holds
    /// <paramref name="query"/>, whatever its case; a blank query matches everyone.</summary>
    public static bool Matches(BrainPerson person, string? query)
    {
        ArgumentNullException.ThrowIfNull(person);
        if (string.IsNullOrWhiteSpace(query)) return true;

        var text = query.Trim();
        return new[] { person.Name, person.Organisation, person.Role }
            .Any(field => field?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true);
    }

    /// <summary>
    /// <paramref name="people"/> grouped by <c>organisation</c>, one whatever its
    /// case or spacing (<see cref="BrainNoteText.NameKey"/>) and labelled by the
    /// spelling most of them use, the groups in alphabetical order, then
    /// <see cref="NoOrganisation"/> last; each group's people by name.
    /// </summary>
    public static IReadOnlyList<BrainOrganisation> Groups(IEnumerable<BrainPerson> people)
    {
        ArgumentNullException.ThrowIfNull(people);

        var list = people.ToList();
        IReadOnlyList<BrainPerson> ByName(IEnumerable<BrainPerson> group) =>
            [.. group.OrderBy(person => person.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(person => person.Path, StringComparer.OrdinalIgnoreCase)];

        var groups = list
            .Where(person => BrainNoteText.NameKey(person.Organisation) is not null)
            .GroupBy(person => BrainNoteText.NameKey(person.Organisation)!, StringComparer.Ordinal)
            .Select(group => new BrainOrganisation(
                group.Key,
                group.GroupBy(person => person.Organisation!, StringComparer.Ordinal)
                    .OrderByDescending(spelling => spelling.Count())
                    .ThenBy(spelling => spelling.Key, StringComparer.Ordinal)
                    .First().Key,
                ByName(group)))
            .OrderBy(group => group.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var none = list.Where(person => BrainNoteText.NameKey(person.Organisation) is null).ToList();
        if (none.Count > 0) groups.Add(new BrainOrganisation(null, NoOrganisation, ByName(none)));
        return groups;
    }

    /// <summary>Whether <paramref name="meeting"/>'s <c>attendees</c> name
    /// <paramref name="person"/>, whatever the case or spacing.</summary>
    public static bool Attended(BrainPerson person, BrainMeeting meeting)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(meeting);

        var key = BrainNoteText.NameKey(person.Name);
        return key is not null && meeting.Attendees.Any(attendee => string.Equals(BrainNoteText.NameKey(attendee), key, StringComparison.Ordinal));
    }

    /// <summary>The <paramref name="meetings"/> <paramref name="person"/> attended,
    /// newest first by <c>date</c>, those with no readable <c>date</c> last.</summary>
    public static IReadOnlyList<BrainMeeting> Met(BrainPerson person, IEnumerable<BrainMeeting> meetings)
    {
        ArgumentNullException.ThrowIfNull(meetings);

        return [.. meetings
            .Where(meeting => Attended(person, meeting))
            .OrderBy(meeting => meeting.Date is null)
            .ThenByDescending(meeting => meeting.Date)
            .ThenBy(meeting => meeting.Path, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The date of the newest of <paramref name="meetings"/> that
    /// <paramref name="person"/> attended; null when none with a readable date did.</summary>
    public static DateOnly? LastMet(BrainPerson person, IEnumerable<BrainMeeting> meetings) =>
        Met(person, meetings).FirstOrDefault()?.Date;

    /// <summary>What a card says of the last meeting: <c>met 3 Dec</c>.</summary>
    public static string MetLabel(DateOnly date) => "met " + date.ToString("d MMM", CultureInfo.InvariantCulture);

    /// <summary>The notes linking to <paramref name="person"/>, each once, by title.</summary>
    public static IReadOnlyList<BrainPersonMention> MentionsOf(BrainPerson person, IEnumerable<BrainPersonMention> mentions)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(mentions);

        return [.. mentions
            .Where(mention => string.Equals(mention.PersonPath, person.Path, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(mention.NotePath, person.Path, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(mention => mention.NotePath, StringComparer.OrdinalIgnoreCase)
            .OrderBy(mention => mention.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(mention => mention.NotePath, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// The area Add person writes into: the first of <paramref name="areas"/> named
    /// <see cref="AreaName"/>, whatever folder it is declared under, or in a
    /// <c>people</c> folder; else the inbox area (<see cref="BrainNoteText.InboxArea"/>).
    /// </summary>
    public static BrainArea Area(IReadOnlyList<BrainArea> areas, IReadOnlyCollection<string>? ignored = null)
    {
        ArgumentNullException.ThrowIfNull(areas);

        return areas.FirstOrDefault(area => string.Equals(area.Name.Trim(), AreaName, StringComparison.OrdinalIgnoreCase))
            ?? areas.FirstOrDefault(area => BrainConventions.SameArea(area.Folder, "people"))
            ?? BrainNoteText.InboxArea(areas, ignored);
    }

    /// <summary>The file Add person names a note for <paramref name="name"/>:
    /// <c>&lt;slug&gt;.md</c> (<see cref="BrainNoteText.FileStemFor"/>).</summary>
    public static string FileName(string name) => BrainNoteText.FileStemFor(name) + ".md";

    /// <summary>
    /// A new person note from <paramref name="template"/> — the Brain's
    /// <c>_templates/person.md</c> — or <see cref="ShippedTemplate"/> when it has none
    /// or it cannot be written into: its heading reading the name, and its
    /// <c>type</c>, <c>role</c>, <c>organisation</c> and <c>life</c> set from the
    /// draft. The template's sections stay, for the person to fill.
    /// </summary>
    public static BrainFieldEdit Compose(BrainPersonDraft draft, string? template)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (BrainNoteText.TitleOf(draft.Name) is null) return new BrainFieldEdit(null, "A person needs a name.");

        var fromTemplate = string.IsNullOrWhiteSpace(template) ? null : ComposeFrom(draft, template);
        return fromTemplate is { Edited: true } ? fromTemplate : ComposeFrom(draft, ShippedTemplate);
    }

    private static BrainFieldEdit ComposeFrom(BrainPersonDraft draft, string template)
    {
        var edit = BrainNoteLinks.SetTitle(template, draft.Name);
        foreach (var (key, value) in new (string, string?)[]
                 {
                     ("type", NoteType),
                     ("role", BrainNoteText.TitleOf(draft.Role)),
                     ("organisation", BrainNoteText.TitleOf(draft.Organisation)),
                     (BrainLife.Field, BrainLife.Parse(draft.Life) ?? BrainLife.Work),
                 })
        {
            if (edit.Text is not { } text) return edit;
            edit = BrainNoteLinks.SetField(text, key, value);
        }

        return edit;
    }
}
