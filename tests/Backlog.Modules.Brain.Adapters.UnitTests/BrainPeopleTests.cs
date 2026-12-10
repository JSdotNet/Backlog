namespace Backlog.Modules.Brain.Adapters.UnitTests;

/// <summary>
/// The People view's pure rules (<c>.devbook/domain/brain/features.md#people</c>):
/// a person note read the way the clarify queue reads one, the search, one
/// organisation whatever its case or spacing, which meetings name a person, the
/// people area, and the text Add person composes.
/// </summary>
public sealed class BrainPeopleTests
{
    private static BrainPerson Person(string name, string? organisation = null, string? role = null) =>
        new($"people/{BrainNoteText.FileStemFor(name)}.md", name, role, organisation, null, false);

    private static BrainMeeting Meeting(string path, string? date, params string[] attendees) =>
        new(path, path, date is null ? null : DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), null, attendees, [], null, BrainMeetingState.Processed, false, [], []);

    [Fact]
    public void A_person_note_reads_its_name_role_organisation_and_life()
    {
        var person = BrainPeople.Parse(
            "people/anna-de-vries.md",
            "# Anna de Vries\n\n```meta\ntype: person\nrole: Architect\norganisation: Gemeente  Amsterdam\nlife: work\n```\n\nMet at the kick-off.\n")!;

        Assert.Equal("Anna de Vries", person.Name);
        Assert.Equal("Architect", person.Role);
        Assert.Equal("Gemeente Amsterdam", person.Organisation);
        Assert.Equal(BrainLife.Work, person.Life);
        Assert.Equal("AV", person.Initials);
        Assert.Null(BrainPeople.Parse("people/a.md", "# A\n\n```meta\ntype: meeting-note\n```\n"));
        Assert.NotNull(BrainPeople.Parse("people/b.md", "# B\n\n```meta\ntype: [person, contact]\n```\n"));
    }

    [Fact]
    public void The_search_matches_name_organisation_or_role_whatever_its_case()
    {
        var anna = Person("Anna de Vries", "Gemeente Amsterdam", "Architect");
        var bo = Person("Bo Li", "ACME", "Product owner");

        Assert.Equal([anna], new[] { anna, bo }.Where(person => BrainPeople.Matches(person, "architect")));
        Assert.Equal([bo], new[] { anna, bo }.Where(person => BrainPeople.Matches(person, "acme")));
        Assert.Equal([anna], new[] { anna, bo }.Where(person => BrainPeople.Matches(person, "VRIES")));
        Assert.DoesNotContain(new[] { anna, bo }, person => BrainPeople.Matches(person, "zz"));
        Assert.True(BrainPeople.Matches(anna, "  "));
    }

    [Fact]
    public void The_groups_are_one_organisation_whatever_its_case_or_spacing_in_alphabetical_order_with_none_last()
    {
        var groups = BrainPeople.Groups(
        [
            Person("Bo Li", "Gemeente Amsterdam"),
            Person("Anna de Vries", "gemeente  amsterdam "),
            Person("Carl Smit", "ACME"),
            Person("Dirk Jansen"),
            Person("Eva Bakker", "Gemeente Amsterdam"),
        ]);

        Assert.Equal(["ACME 1", "Gemeente Amsterdam 3", "No organisation 1"], groups.Select(group => $"{group.Label} {group.People.Count}"));
        Assert.Equal(["Anna de Vries", "Bo Li", "Eva Bakker"], groups[1].People.Select(person => person.Name));
        Assert.Null(groups[^1].Key);
    }

    [Fact]
    public void Met_lists_the_meetings_naming_the_person_whatever_the_spelling_newest_first_and_undated_last()
    {
        var anna = Person("Anna de Vries");
        IReadOnlyList<BrainMeeting> meetings =
        [
            Meeting("a.md", "2026-11-20", "Anna de Vries"),
            Meeting("b.md", null, "ANNA DE VRIES"),
            Meeting("c.md", "2026-12-03", "anna  de vries", "Bo Li"),
            Meeting("d.md", "2026-12-05", "Bo Li"),
        ];

        Assert.Equal(["c.md", "a.md", "b.md"], BrainPeople.Met(anna, meetings).Select(meeting => meeting.Path));
        Assert.Equal(new DateOnly(2026, 12, 3), BrainPeople.LastMet(anna, meetings));
        Assert.Equal("met 3 Dec", BrainPeople.MetLabel(new DateOnly(2026, 12, 3)));
        Assert.Null(BrainPeople.LastMet(Person("Dirk Jansen"), meetings));
        Assert.Null(BrainPeople.LastMet(anna, [Meeting("b.md", null, "Anna de Vries")]));
    }

    [Fact]
    public void Mentioned_in_lists_each_other_note_once_by_title()
    {
        var anna = Person("Anna de Vries");
        IReadOnlyList<BrainPersonMention> mentions =
        [
            new(anna.Path, "projects/portal.md", "Portal", BrainLife.Work),
            new(anna.Path, "projects/portal.md", "Portal", BrainLife.Work),
            new(anna.Path, "areas/hiring.md", "Hiring", BrainLife.Work),
            new(anna.Path, anna.Path, "Anna de Vries", BrainLife.Work),
            new("people/bo-li.md", "projects/portal.md", "Portal", BrainLife.Work),
        ];

        Assert.Equal(["areas/hiring.md", "projects/portal.md"], BrainPeople.MentionsOf(anna, mentions).Select(mention => mention.NotePath));
    }

    [Fact]
    public void The_people_area_is_the_one_named_people_or_a_people_folder_else_the_inbox()
    {
        BrainArea inbox = new("Inbox", "_inbox", 1);

        Assert.Equal("contacts", BrainPeople.Area([inbox, new("People", "contacts", 2)]).Folder);
        Assert.Equal("people", BrainPeople.Area([inbox, new("People", "people", 2), new("Projects", "projects", 3)]).Folder);
        Assert.Equal("_people", BrainPeople.Area([inbox, new("Folks", "_people", 2)]).Folder);
        Assert.Equal("_inbox", BrainPeople.Area([inbox, new("Projects", "projects", 2)]).Folder);
        Assert.Equal("anna-de-vries.md", BrainPeople.FileName("Anna de Vries"));
    }

    [Fact]
    public void Add_person_fills_the_template_and_falls_back_to_the_shipped_fields()
    {
        var draft = new BrainPersonDraft("Anna de Vries", "Architect", " Gemeente Amsterdam ", null);

        var shipped = BrainPeople.Compose(draft, null);
        Assert.Equal("# Anna de Vries\n\n```meta\ntype: person\nrole: Architect\norganisation: Gemeente Amsterdam\nlife: work\n```\n", shipped.Text);

        var own = BrainPeople.Compose(draft with { Role = null, Life = "personal" }, "# Name\n\n```meta\ntype: person\nlife: work\nrole:\norganisation:\nbirthday:\n```\n\n## Notes\n");
        Assert.Equal("# Anna de Vries\n\n```meta\ntype: person\nlife: personal\nrole:\norganisation: Gemeente Amsterdam\nbirthday:\n```\n\n## Notes\n", own.Text);

        // A template with no block to write into gives way to the shipped fields.
        Assert.Equal(shipped.Text, BrainPeople.Compose(draft, "# Name\n\nNo block here.\n").Text);
        Assert.False(BrainPeople.Compose(draft with { Name = "  " }, null).Edited);
    }
}
