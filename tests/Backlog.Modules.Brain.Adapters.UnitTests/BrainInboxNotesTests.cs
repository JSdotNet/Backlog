namespace Backlog.Modules.Brain.Adapters.UnitTests;

/// <summary>
/// The clarify queue's pure rules (<c>.devbook/domain/brain/features.md#clarify-queue</c>):
/// a row is titled by the note's title or first line and never its file name, the
/// queue groups by type, action lines are found by the three fixed rules, and the
/// stamp, the copy and the journal lines keep the person's words unchanged.
/// </summary>
public sealed class BrainInboxNotesTests
{
    private static readonly DateOnly Written = new(2026, 11, 20);

    /// <summary>In LF whatever endings this file was checked out with.</summary>
    private static readonly string Meeting = """
        # Grootboek — Amsterdam

        ```meta
        type: meeting-note
        date: 2026-10-01
        customer: Amsterdam
        life: work
        suggested: /areas/work/customers/amsterdam/meetings/
        ```

        mail 26-08 · klik demo
        Uitzoeken: betalingen feature (tussenrekening)
        Nazorg nog ondersteunen!
        - [ ] Dossier sluiten
        - [x] Demo gegeven
        Virtuele vs IBAN rekening?
        """.ReplaceLineEndings("\n");

    [Fact]
    public void A_note_reads_its_title_fields_life_suggestion_and_words()
    {
        var note = BrainInboxNotes.Read("_inbox/amsterdam/meeting 01-10-2026.md", Meeting, Written);

        Assert.Equal("Grootboek — Amsterdam", note.Title);
        Assert.Equal("meeting-note", note.Type);
        Assert.Equal("Meetings to process", note.Group);
        Assert.Equal("Meeting", note.Kind);
        Assert.Equal("M", note.Mark);
        Assert.Equal(new DateOnly(2026, 10, 1), note.Date);
        Assert.Equal("work", note.Life);
        Assert.Equal("areas/work/customers/amsterdam/meetings", note.Suggested);
        Assert.Equal(["type", "date", "customer", "life", "suggested"], note.Properties.Select(p => p.Key));
        Assert.Equal("mail 26-08 · klik demo", note.Words[0]);
        Assert.Equal("Virtuele vs IBAN rekening?", note.Words[^1]);
    }

    [Fact]
    public void Action_lines_are_open_items_lines_ending_in_a_bang_and_lines_starting_with_a_verb()
    {
        var note = BrainInboxNotes.Read("_inbox/m.md", Meeting, Written);

        Assert.Equal(
            ["Uitzoeken: betalingen feature (tussenrekening)", "Nazorg nog ondersteunen", "Dossier sluiten"],
            note.ActionLines.Select(a => a.Text));
        Assert.Equal([1, 2, 3], note.ActionLines.Select(a => a.Index));
        Assert.Equal("Meeting · 1 Oct · 3 action lines", BrainInboxNotes.MetaLine(note));
    }

    [Fact]
    public void A_fenced_line_or_a_heading_is_never_an_action()
    {
        var lines = BrainInboxNotes.ActionLines(["```", "call nobody!", "```", "## Call list", "Call Anna"]);

        Assert.Equal(["Call Anna"], lines.Select(a => a.Text));
    }

    [Fact]
    public void A_capture_without_a_heading_is_titled_by_its_first_line_not_its_file_name()
    {
        var note = BrainInboxNotes.Read("_inbox/capture 05-11-2026.md", "get new running shoes before december\n", Written);

        Assert.Equal("get new running shoes before december", note.Title);
        Assert.Equal("Captures", note.Group);
        Assert.Equal(new DateOnly(2026, 11, 5), note.Date);
        Assert.Null(note.Life);
        Assert.Single(note.ActionLines);
    }

    [Fact]
    public void A_block_above_the_words_is_read_and_its_life_comes_from_the_folder_otherwise()
    {
        var note = BrainInboxNotes.Read("_inbox/personal/idea.md", "```meta\ntype: highlight\nbook: GTD\n```\n\nYour mind is for having ideas.\n", Written);

        Assert.Equal("Book highlights", note.Group);
        Assert.Equal("personal", note.Life);
        Assert.Equal("Your mind is for having ideas.", note.Title);
        Assert.Equal(Written, note.Date);
        Assert.Empty(note.ActionLines);
    }

    [Fact]
    public void The_queue_groups_by_type_in_order_oldest_first_and_counts_the_oldest_age()
    {
        BrainInboxNote[] notes =
        [
            BrainInboxNotes.Read("_inbox/b.md", "```meta\ntype: highlight\n```\nquote\n", new(2026, 11, 12)),
            BrainInboxNotes.Read("_inbox/c2.md", "later\n", new(2026, 11, 5)),
            BrainInboxNotes.Read("_inbox/c1.md", "earlier\n", new(2026, 11, 4)),
            BrainInboxNotes.Read("_inbox/m.md", Meeting, Written),
        ];

        var groups = BrainInboxNotes.Group(notes);

        Assert.Equal(["Meetings to process", "Captures", "Book highlights"], groups.Select(g => g.Name));
        Assert.Equal(["_inbox/c1.md", "_inbox/c2.md"], groups[1].Notes.Select(n => n.Path));
        Assert.Equal(61, BrainInboxNotes.OldestAgeDays(notes, new DateOnly(2026, 12, 1)));
    }

    [Fact]
    public void Search_matches_every_word_in_title_fields_or_words()
    {
        var note = BrainInboxNotes.Read("_inbox/m.md", Meeting, Written);

        Assert.True(BrainInboxNotes.Matches(note, "amsterdam #work"));
        Assert.True(BrainInboxNotes.Matches(note, "IBAN"));
        Assert.False(BrainInboxNotes.Matches(note, "amsterdam rotterdam"));
    }

    [Fact]
    public void Stamp_adds_filed_as_the_blocks_last_line_and_keeps_every_other_line()
    {
        var stamped = BrainInboxNotes.Stamp(Meeting, new DateOnly(2026, 12, 1));

        Assert.Equal(Meeting.Replace("meetings/\n```", "meetings/\nfiled: 2026-12-01\n```", StringComparison.Ordinal), stamped);
        Assert.Equal(stamped, BrainInboxNotes.Stamp(stamped, new DateOnly(2026, 12, 2)));
    }

    [Fact]
    public void Stamp_on_a_note_without_a_block_writes_one_above_its_words()
    {
        Assert.Equal("```meta\nfiled: 2026-12-01\n```\n\nbuy milk\n", BrainInboxNotes.Stamp("buy milk\n", new DateOnly(2026, 12, 1)));
        Assert.Equal("# Milk\n\n```meta\nfiled: 2026-12-01\n```\n\nbuy milk", BrainInboxNotes.Stamp("# Milk\n\nbuy milk", new DateOnly(2026, 12, 1)));
    }

    [Fact]
    public void The_copy_keeps_the_fields_but_suggested_names_its_source_and_keeps_the_words()
    {
        var note = BrainInboxNotes.Read("_inbox/amsterdam/meeting 01-10-2026.md", Meeting, Written);

        var copy = BrainInboxNotes.Copy(note, Meeting, "areas/work/meetings/meeting 01-10-2026.md", "archive/processed/meeting 01-10-2026.md");

        Assert.StartsWith("# Grootboek — Amsterdam\n\n```meta\ntype: meeting-note\ndate: 2026-10-01\ncustomer: Amsterdam\nlife: work\nsource: archive/processed/meeting 01-10-2026.md\n```\n\n", copy);
        Assert.DoesNotContain("suggested", copy, StringComparison.Ordinal);
        Assert.Contains("[Original note](../../../archive/processed/meeting%2001-10-2026.md)", copy, StringComparison.Ordinal);
        Assert.EndsWith(string.Join('\n', note.Words) + "\n", copy);
    }

    [Fact]
    public void Journal_lines_open_with_the_time_and_title_and_carry_the_rest_indented()
    {
        var note = BrainInboxNotes.Read("_inbox/c.md", "```meta\nlife: personal\n```\n\nCall the vet\nabout the cat flap\n", Written);

        var lines = BrainInboxNotes.JournalLines(note, new TimeOnly(9, 5), BrainInboxNotes.JournalDayPath(new DateOnly(2026, 12, 1)), "archive/processed/c.md");

        Assert.Equal("journal/2026/12/2026-12-01.md", BrainInboxNotes.JournalDayPath(new DateOnly(2026, 12, 1)));
        Assert.Equal("- 09:05 Call the vet ([note](../../../archive/processed/c.md)) #personal\n  about the cat flap\n", lines);
    }
}
