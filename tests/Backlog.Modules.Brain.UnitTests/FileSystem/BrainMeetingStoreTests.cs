namespace Backlog.Modules.Brain.UnitTests.FileSystem;

/// <summary>
/// The Meetings collection against a real Brain folder
/// (<c>.devbook/domain/brain/features.md#meetings</c>): every meeting note, to
/// process in the inbox area and processed anywhere else, a processed original
/// marked hidden, and New meeting writing one new file into the inbox area and
/// nothing else. The database's rows are handed in, as the store's seam allows.
/// </summary>
public sealed class BrainMeetingStoreTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("brain-meeting-store-tests");

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BrainMeetingStore Store(params string[] indexed) =>
        new(new BrainFolderSource(() => _temp.Path), _ => indexed);

    private void Write(string relativePath, string text)
    {
        var path = _temp.Combine(relativePath.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private string Read(string relativePath) => File.ReadAllText(_temp.Combine(relativePath.Split('/')));

    private static string Meeting(string title, string date, string? customer = null, string? life = null) =>
        $"# {title}\n\n```meta\ntype: meeting-note\ndate: {date}\n"
        + (customer is null ? string.Empty : $"customer: {customer}\n")
        + (life is null ? string.Empty : $"life: {life}\n")
        + "```\n";

    [Fact]
    public async Task Meetings_in_the_inbox_are_to_process_and_one_filed_elsewhere_is_processed()
    {
        Write("_inbox/amsterdam/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01", "Amsterdam"));
        Write("_inbox/meeting 2026-12-03.md", Meeting("Sync", "2026-12-03"));
        Write("_inbox/capture.md", "# Not a meeting\n\n```meta\ntype: note\n```\n");
        Write("Work/projects/review.md", Meeting("Review", "2026-11-20", "Rotterdam"));
        Write("_templates/meeting-note.md", Meeting("Meeting title", "YYYY-MM-DD"));
        Write("_inbox/.draft/meeting.md", Meeting("Draft", "2026-12-01"));

        var meetings = await Store("Work/projects/review.md", "_templates/meeting-note.md").ReadAsync(Ct);

        Assert.Equal(
            ["Work/projects/review.md:Processed", "_inbox/amsterdam/meeting 2026-12-01.md:ToProcess", "_inbox/meeting 2026-12-03.md:ToProcess"],
            meetings.Select(meeting => $"{meeting.Path}:{meeting.State}").Order(StringComparer.Ordinal));
        Assert.All(meetings, meeting => Assert.False(meeting.Hidden));
        Assert.Equal("work", meetings.Single(meeting => meeting.Title == "Review").Life);
    }

    [Fact]
    public async Task A_processed_original_under_an_ignored_folder_is_marked_hidden()
    {
        Write("CONVENTIONS.md", "# Conventions\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        Write("areas/kick-off.md", Meeting("Kick-off", "2026-12-01"));
        Write("archive/processed/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01"));

        var meetings = await Store("areas/kick-off.md", "archive/processed/meeting 2026-12-01.md").ReadAsync(Ct);

        Assert.Equal(2, meetings.Count);
        Assert.All(meetings, meeting => Assert.Equal(BrainMeetingState.Processed, meeting.State));
        Assert.True(meetings.Single(meeting => meeting.Path.StartsWith("archive/", StringComparison.Ordinal)).Hidden);
        Assert.False(meetings.Single(meeting => meeting.Path.StartsWith("areas/", StringComparison.Ordinal)).Hidden);
    }

    /// <summary>No <c>CONVENTIONS.md</c>: the default Ignore still hides the
    /// filed original, so a filed meeting is not counted twice.</summary>
    [Fact]
    public async Task Without_conventions_a_processed_original_is_still_hidden()
    {
        Write("areas/kick-off.md", Meeting("Kick-off", "2026-12-01"));
        Write("archive/processed/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01"));

        var meetings = await Store("areas/kick-off.md", "archive/processed/meeting 2026-12-01.md").ReadAsync(Ct);

        Assert.True(meetings.Single(meeting => meeting.Path.StartsWith("archive/", StringComparison.Ordinal)).Hidden);
        Assert.False(meetings.Single(meeting => meeting.Path.StartsWith("areas/", StringComparison.Ordinal)).Hidden);
    }

    /// <summary>The deeper ignored folders are walked as well as asked of the
    /// database, so a processed original is found — hidden, for Show hidden to bring
    /// back under Processed — before any database is built.</summary>
    [Fact]
    public async Task A_processed_original_is_found_hidden_without_the_database()
    {
        Write("CONVENTIONS.md", "# Conventions\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        Write("archive/processed/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01"));
        Write("archive/processed/capture.md", "# A capture\n\nNo type at all.\n");

        var meeting = Assert.Single(await Store().ReadAsync(Ct));

        Assert.Equal("archive/processed/meeting 2026-12-01.md", meeting.Path);
        Assert.Equal(BrainMeetingState.Processed, meeting.State);
        Assert.True(meeting.Hidden);
    }

    [Fact]
    public async Task A_brain_that_is_not_set_up_has_no_meetings_and_refuses_new_meeting()
    {
        var store = new BrainMeetingStore(new BrainFolderSource(() => null), _ => []);

        Assert.Empty(await store.ReadAsync(Ct));
        Assert.False((await store.AddAsync(new BrainMeetingDraft("Kick-off", new DateOnly(2026, 12, 8), null, null), Ct)).Written);
    }

    [Fact]
    public async Task New_meeting_takes_the_next_free_name_beside_the_one_that_day_and_overwrites_nothing()
    {
        var first = Meeting("Kick-off", "2026-12-08", "Amsterdam");
        Write("_inbox/amsterdam/meeting 2026-12-08.md", first);
        var store = Store();

        var added = await store.AddAsync(new BrainMeetingDraft("Follow-up", new DateOnly(2026, 12, 8), "Amsterdam", null), Ct);

        Assert.True(added.Written, added.Error);
        Assert.Equal("_inbox/amsterdam/meeting 2026-12-08-2.md", added.RelativePath);
        Assert.Equal(first, Read("_inbox/amsterdam/meeting 2026-12-08.md"));

        var written = Read("_inbox/amsterdam/meeting 2026-12-08-2.md");
        Assert.StartsWith("# Follow-up\n", written, StringComparison.Ordinal);
        Assert.Contains("customer: Amsterdam\n", written, StringComparison.Ordinal);
        Assert.Contains("date: 2026-12-08\n", written, StringComparison.Ordinal);
        Assert.Contains("life: work\n", written, StringComparison.Ordinal);

        // The shipped template's sections stay for the person to fill.
        Assert.Contains("## Actions", written, StringComparison.Ordinal);

        var meeting = Assert.Single(await store.ReadAsync(Ct), m => m.Path == added.RelativePath);
        Assert.Equal(BrainMeetingState.ToProcess, meeting.State);
        Assert.Equal("Follow-up", meeting.Title);
    }

    [Fact]
    public async Task New_meeting_writes_from_the_brains_own_template_and_into_the_inbox_without_a_customer()
    {
        Write("_templates/meeting-note.md", "# Meeting title\n\n```meta\ntype: meeting-note\nlife: work\ndate: YYYY-MM-DD\ncustomer:\nattendees: []\ntasks: []\n```\n\n## Agenda\n");

        var added = await Store().AddAsync(new BrainMeetingDraft("Family planning", new DateOnly(2026, 12, 9), "  ", "personal"), Ct);

        Assert.Equal("_inbox/meeting 2026-12-09.md", added.RelativePath);
        Assert.Equal(
            "# Family planning\n\n```meta\ntype: meeting-note\nlife: personal\ndate: 2026-12-09\ncustomer:\nattendees: []\ntasks: []\n```\n\n## Agenda\n",
            Read("_inbox/meeting 2026-12-09.md"));
    }
}
