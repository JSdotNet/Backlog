namespace Backlog.Modules.Brain.Adapters.UnitTests;

/// <summary>
/// The Meetings view's pure rules (<c>.devbook/domain/brain/features.md#meetings</c>):
/// a meeting note read the way the clarify queue reads one, its actions pill and
/// action lines, one customer whatever its case or spacing, the twelve weeks of the
/// strip, the months of the list, and the text New meeting composes.
/// </summary>
public sealed class BrainMeetingsTests
{
    private const string Planning = "# Planning\n\n```meta\ntype: meeting-note\ndate: 2026-12-01\ncustomer: Amsterdam\nattendees: [Anna de Vries, Bo Li]\ntasks: []\n```\n\n## Actions\n\n- [ ] Share the demo build\n- [ ] Plan the rollout\n- [x] Agree on the scope\n- [ ]\n\n## Raw notes\n\nThe notes as taken, unchanged.\n";

    private static BrainMeeting Meeting(string path, string? date, string? customer = null, BrainMeetingState state = BrainMeetingState.ToProcess) =>
        new(path, path, date is null ? null : DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), customer, [], [], null, state, false, [], []);

    [Fact]
    public void A_meeting_note_reads_its_fields_its_open_lines_and_its_ticked_items()
    {
        var meeting = BrainMeetings.Parse("_inbox/amsterdam/meeting 2026-12-01.md", Planning, BrainMeetingState.ToProcess)!;

        Assert.Equal("Planning", meeting.Title);
        Assert.Equal(new DateOnly(2026, 12, 1), meeting.Date);
        Assert.Equal("Amsterdam", meeting.Customer);
        Assert.Equal(["Anna de Vries", "Bo Li"], meeting.Attendees);
        Assert.Empty(meeting.Tasks);
        Assert.Equal(["Share the demo build", "Plan the rollout"], meeting.OpenLines);
        Assert.Equal(["Agree on the scope"], meeting.DoneLines);
        Assert.Equal("2 open", meeting.ActionsPill);
        Assert.Equal(
            [BrainMeetingActionTag.Open, BrainMeetingActionTag.Open, BrainMeetingActionTag.Done],
            meeting.Actions.Select(action => action.Tag));
    }

    [Fact]
    public void Filed_tasks_replace_the_open_lines_in_the_pill_and_the_action_lines()
    {
        var filed = Planning.Replace("tasks: []", "tasks: [T-1, T-2]", StringComparison.Ordinal);

        var meeting = BrainMeetings.Parse("areas/planning.md", filed, BrainMeetingState.Processed)!;

        Assert.Equal("2 filed", meeting.ActionsPill);
        Assert.Equal(
            ["T-1:Task", "T-2:Task", "Agree on the scope:Done"],
            meeting.Actions.Select(action => $"{action.Text}:{action.Tag}"));
    }

    [Fact]
    public void A_note_that_is_no_meeting_or_has_no_readable_date_reads_as_such()
    {
        Assert.Null(BrainMeetings.Parse("_inbox/a.md", "# A\n\n```meta\ntype: note\n```\n", BrainMeetingState.ToProcess));

        var undated = BrainMeetings.Parse("_inbox/meeting 2026-12-01.md", "# Plain\n\n```meta\ntype: [meeting-note]\ndate: YYYY-MM-DD\n```\n\nNothing to do.\n", BrainMeetingState.ToProcess)!;
        Assert.Null(undated.Date);
        Assert.Null(undated.ActionsPill);
    }

    [Fact]
    public void A_customer_is_one_whatever_its_case_or_spacing()
    {
        IReadOnlyList<BrainMeeting> meetings =
        [
            Meeting("a.md", "2026-12-01", "Amsterdam"),
            Meeting("b.md", "2026-12-02", "Amsterdam"),
            Meeting("c.md", "2026-12-03", "amsterdam "),
            Meeting("d.md", "2026-12-04"),
            Meeting("e.md", "2026-12-05", "Breda"),
        ];

        var customers = BrainMeetings.Customers(meetings);

        Assert.Equal(["Amsterdam:3", "Breda:1"], customers.Select(customer => $"{customer.Label}:{customer.Count}"));
        Assert.Equal(BrainMeetings.CustomerKey("  AMSTERDAM"), customers[0].Key);
    }

    [Fact]
    public void The_strip_is_twelve_weeks_from_monday_ending_with_the_current_week()
    {
        var today = new DateOnly(2026, 12, 8); // a Tuesday
        IReadOnlyList<BrainMeeting> meetings =
        [
            Meeting("a.md", "2026-12-07"),
            Meeting("b.md", "2026-12-13", state: BrainMeetingState.Processed),
            Meeting("c.md", "2026-12-08"),
            Meeting("d.md", "2026-09-07"), // 13 weeks back
            Meeting("e.md", null),
        ];

        var weeks = BrainMeetings.Weeks(meetings, today);

        Assert.Equal(12, weeks.Count);
        Assert.Equal(new DateOnly(2026, 12, 7), weeks[^1].Start);
        Assert.True(weeks[^1].Current);
        Assert.Equal(3, weeks[^1].Count);
        Assert.Equal(new DateOnly(2026, 9, 21), weeks[0].Start);
        Assert.Equal(3, weeks.Sum(week => week.Count));
        Assert.Single(weeks, week => week.Current);
    }

    [Fact]
    public void The_list_groups_by_month_newest_first_with_no_date_last()
    {
        var months = BrainMeetings.Months(
        [
            Meeting("nov.md", "2026-11-20"),
            Meeting("none.md", null),
            Meeting("dec-1.md", "2026-12-01"),
            Meeting("dec-3.md", "2026-12-03"),
        ]);

        Assert.Equal(["December 2026", "November 2026", "No date"], months.Select(month => month.Name));
        Assert.Equal(["dec-3.md", "dec-1.md"], months[0].Meetings.Select(meeting => meeting.Path));
    }

    [Fact]
    public void Initials_are_the_first_and_last_word()
    {
        Assert.Equal("AV", BrainMeetings.Initials("Anna de Vries"));
        Assert.Equal("BL", BrainMeetings.Initials("Bo Li"));
        Assert.Equal("E", BrainMeetings.Initials("Eva"));
    }

    [Fact]
    public void New_meeting_fills_the_template_and_falls_back_to_the_shipped_one()
    {
        var draft = new BrainMeetingDraft("Follow-up", new DateOnly(2026, 12, 8), "Amsterdam", null);

        var composed = BrainMeetings.Compose(draft, "no block here", BrainMeetingStore.ShippedTemplate);

        Assert.True(composed.Edited);
        Assert.StartsWith("# Follow-up\n\n```meta\ntype: meeting-note\nlife: work\ndate: 2026-12-08\ncustomer: Amsterdam\n", composed.Text, StringComparison.Ordinal);
        Assert.Equal("meeting 2026-12-08.md", BrainMeetings.FileName(draft.Date));
        Assert.Equal("amsterdam", BrainMeetings.CustomerFolder(" Amsterdam "));
        Assert.Null(BrainMeetings.CustomerFolder(" "));
        Assert.False(BrainMeetings.Compose(draft with { Title = " " }, null, BrainMeetingStore.ShippedTemplate).Edited);
    }
}
