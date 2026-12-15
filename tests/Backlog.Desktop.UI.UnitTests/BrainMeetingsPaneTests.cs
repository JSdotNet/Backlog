using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Meetings collection tab as a view of its own
/// (<c>.devbook/domain/brain/features.md#meetings</c>, the canvas's Meetings artboard):
/// To process, Processed and All with their counts, the Customer list, the Last 12
/// weeks strip, the list by month, the selected meeting with its attendees and
/// action lines, Process meeting handing the note to the clarify queue, the life
/// lens, and New meeting — over a real Brain folder, so a write is seen on disk.
/// </summary>
public sealed class BrainMeetingsPaneTests
{
    /// <summary>Tuesday 8 December 2026, the day every test runs on.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    private static string Meeting(
        string title,
        string date,
        string? customer = null,
        string? attendees = null,
        string? tasks = null,
        string? life = null,
        string body = "") =>
        $"# {title}\n\n```meta\ntype: meeting-note\ndate: {date}\n"
        + (customer is null ? string.Empty : $"customer: {customer}\n")
        + (attendees is null ? string.Empty : $"attendees: [{attendees}]\n")
        + $"tasks: [{tasks}]\n"
        + (life is null ? string.Empty : $"life: {life}\n")
        + "```\n" + (body.Length == 0 ? string.Empty : "\n" + body);

    /// <summary>A Brain with the Meetings store composed, the meeting notes the
    /// database would know handed in as <paramref name="indexed"/>, the clock on
    /// <see cref="Now"/>, and the inbox's clarify queue.</summary>
    private static DevbookPaneBrainHarness Brain(params string[] indexed)
    {
        var harness = DevbookPaneBrainHarness.Create();
        harness.Context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        harness.Context.Services.AddSingleton<IBrainMeetings>(new BrainMeetingStore(harness.Brain, _ => indexed));
        harness.Context.Services.AddSingleton<IBrainInbox>(new BrainInbox(harness.Brain));
        return harness;
    }

    private static IRenderedComponent<DevbookPane> OpenMeetings(DevbookPaneBrainHarness harness)
    {
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("Meetings", DevbookPaneBrainHarness.Tabs(component)));
        component.FindAll(".devbook-stack__nav-item").Single(tab => tab.TextContent.Trim() == "Meetings").Click();
        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='brain-meetings-reading']")));
        return component;
    }

    private static string Text(IRenderedComponent<DevbookPane> component, string testId) =>
        component.Find($"[data-testid='{testId}']").TextContent.Trim();

    private static IReadOnlyList<string> Texts(IRenderedComponent<DevbookPane> component, string testId) =>
        [.. component.FindAll($"[data-testid='{testId}']").Select(element => element.TextContent.Trim())];

    private static IReadOnlyList<string> RowPaths(IRenderedComponent<DevbookPane> component) =>
        [.. component.FindAll("[data-testid='brain-meetings-row']").Select(row => row.GetAttribute("data-path")!)];

    private static IReadOnlyList<string> Customers(IRenderedComponent<DevbookPane> component) =>
        [.. component.FindAll("[data-testid='brain-meetings-customers'] [role='radio']").Select(option => string.Join(' ', option.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))];

    private static IReadOnlyList<int> StripCounts(IRenderedComponent<DevbookPane> component)
    {
        var label = component.Find("[data-testid='brain-meetings-weeks']").GetAttribute("aria-label")!;
        Assert.StartsWith("Meetings per week over the last 12 weeks: ", label, StringComparison.Ordinal);
        return [.. label[(label.IndexOf(": ", StringComparison.Ordinal) + 2)..].Split(", ").Select(int.Parse)];
    }

    [Fact]
    public async Task The_meetings_tab_opens_on_to_process_with_the_inbox_notes_and_no_chapter_tree()
    {
        await using var harness = Brain("Work/projects/review.md");
        harness.WriteNote("_inbox/amsterdam/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01", "Amsterdam"));
        harness.WriteNote("_inbox/meeting 2026-12-03.md", Meeting("Sync", "2026-12-03"));
        harness.WriteNote("Work/projects/review.md", Meeting("Review", "2026-11-20", "Rotterdam"));

        var component = OpenMeetings(harness);

        Assert.Empty(component.FindAll(".devbook-stack__menu-column"));
        component.WaitForAssertion(() =>
        {
            Assert.Equal("true", component.Find("[data-testid='brain-meetings-chip-to-process']").GetAttribute("aria-checked"));
            Assert.Equal("· 2", Text(component, "brain-meetings-count-to-process"));
            Assert.Equal("· 1", Text(component, "brain-meetings-count-processed"));
            Assert.Equal("· 3", Text(component, "brain-meetings-count-all"));
        });
        Assert.Equal(["_inbox/meeting 2026-12-03.md", "_inbox/amsterdam/meeting 2026-12-01.md"], RowPaths(component));
        Assert.Equal(["To process", "To process"], Texts(component, "brain-meetings-row-state"));
    }

    [Fact]
    public async Task A_processed_original_shows_under_processed_only_with_show_hidden()
    {
        await using var harness = Brain("areas/kick-off.md", "archive/processed/meeting 2026-12-01.md");
        harness.WriteNote("CONVENTIONS.md", "# Conventions\n\n## Ignore\n\n- `_templates`\n- `archive/processed`\n");
        harness.WriteNote("areas/kick-off.md", Meeting("Kick-off", "2026-12-01"));
        harness.WriteNote("archive/processed/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01"));

        var component = OpenMeetings(harness);
        await component.ClickAsync("[data-testid='brain-meetings-chip-processed']");
        component.WaitForAssertion(() => Assert.Equal("· 1", Text(component, "brain-meetings-count-processed")));

        harness.ShowHidden.SetShown(true);

        component.WaitForAssertion(() => Assert.Equal("· 2", Text(component, "brain-meetings-count-processed")));
    }

    [Fact]
    public async Task A_customer_is_one_whatever_its_case_or_spacing_and_narrows_the_list()
    {
        await using var harness = Brain();
        harness.WriteNote("_inbox/amsterdam/meeting 2026-12-01.md", Meeting("One", "2026-12-01", "Amsterdam"));
        harness.WriteNote("_inbox/amsterdam/meeting 2026-12-02.md", Meeting("Two", "2026-12-02", "Amsterdam"));
        harness.WriteNote("_inbox/amsterdam/meeting 2026-12-03.md", Meeting("Three", "2026-12-03", "amsterdam "));
        harness.WriteNote("_inbox/meeting 2026-12-04.md", Meeting("Four", "2026-12-04"));

        var component = OpenMeetings(harness);
        component.WaitForAssertion(() => Assert.Equal(["All customers 4", "Amsterdam 3", "No customer 1"], Customers(component)));

        await component.ClickAsync("[data-testid='brain-meetings-customer-amsterdam']");

        component.WaitForAssertion(() => Assert.Equal(["Three", "Two", "One"], Texts(component, "brain-meetings-row-title")));
    }

    [Fact]
    public async Task The_strip_counts_this_weeks_meetings_whatever_the_chip_and_marks_the_current_week()
    {
        await using var harness = Brain("meetings/done.md");
        harness.WriteNote("_inbox/meeting 2026-12-07.md", Meeting("Monday", "2026-12-07"));
        harness.WriteNote("_inbox/meeting 2026-12-08.md", Meeting("Tuesday", "2026-12-08"));
        harness.WriteNote("meetings/done.md", Meeting("Sunday", "2026-12-13"));
        harness.WriteNote("_inbox/meeting 2026-09-07.md", Meeting("Long ago", "2026-09-07"));

        var component = OpenMeetings(harness);

        component.WaitForAssertion(() =>
        {
            var counts = StripCounts(component);
            Assert.Equal(12, counts.Count);
            Assert.Equal(3, counts[^1]);
            Assert.Equal(3, counts.Sum());
        });
        var bars = component.FindAll("[data-testid='brain-meetings-weeks'] .week-spark__bar");
        Assert.Contains("week-spark__bar--current", bars[^1].ClassName, StringComparison.Ordinal);
        Assert.Single(bars, bar => bar.ClassName!.Contains("--current", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_list_is_grouped_by_month_newest_first_and_a_row_reads_day_title_customer_and_attendees()
    {
        await using var harness = Brain("meetings/earlier.md");
        harness.WriteNote("_inbox/amsterdam/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01", "Amsterdam", "Anna de Vries, Bo Li, Eva"));
        harness.WriteNote("meetings/earlier.md", Meeting("Earlier", "2026-11-20", "Rotterdam"));
        harness.WriteNote("_inbox/undated.md", Meeting("Undated", "YYYY-MM-DD"));

        var component = OpenMeetings(harness);
        await component.ClickAsync("[data-testid='brain-meetings-chip-all']");

        component.WaitForAssertion(() => Assert.Equal(["December 2026", "November 2026", "No date"], Texts(component, "brain-meetings-month-name")));
        Assert.Equal("1", Texts(component, "brain-meetings-row-day")[0]);
        Assert.Equal("Tue", Texts(component, "brain-meetings-row-weekday")[0]);
        Assert.Equal("Kick-off", Texts(component, "brain-meetings-row-title")[0]);
        Assert.Equal("Amsterdam · 3", Texts(component, "brain-meetings-row-line")[0]);
    }

    [Fact]
    public async Task The_selected_meeting_shows_open_lines_until_tasks_replace_them_and_the_pill_follows()
    {
        const string Body = "## Actions\n\n- [ ] Share the demo build\n- [ ] Plan the rollout\n- [x] Agree on the scope\n";
        await using var harness = Brain();
        harness.WriteNote("_inbox/amsterdam/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01", "Amsterdam", "Anna de Vries, Bo Li", body: Body));

        var component = OpenMeetings(harness);

        component.WaitForAssertion(() => Assert.Equal("2 open", Text(component, "brain-meetings-row-actions")));
        Assert.Equal(["AV Anna de Vries", "BL Bo Li"], Texts(component, "brain-meetings-attendee").Select(text => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));
        Assert.Equal("Action lines · 3", Text(component, "brain-meetings-actions-heading"));
        Assert.Equal(["open", "open", "done"], Texts(component, "brain-meetings-action-tag"));
        Assert.Equal("Tuesday 1 December 2026 · Amsterdam", Text(component, "brain-meetings-detail-by"));

        // Create n tasks in the clarify queue lists them in the note's tasks.
        harness.WriteNote("_inbox/amsterdam/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01", "Amsterdam", "Anna de Vries, Bo Li", "T-1, T-2", body: Body));
        harness.Brain.NotifyContentChanged();

        component.WaitForAssertion(() => Assert.Equal("2 filed", Text(component, "brain-meetings-row-actions")));
        Assert.Equal("Action lines · 3", Text(component, "brain-meetings-actions-heading"));
        Assert.Equal(["task", "task", "done"], Texts(component, "brain-meetings-action-tag"));
    }

    [Fact]
    public async Task Process_meeting_opens_the_note_in_the_clarify_queue_and_changes_no_file()
    {
        await using var harness = Brain();
        harness.WriteNote("_inbox/meeting 2026-12-03.md", Meeting("Sync", "2026-12-03"));
        harness.WriteNote("_inbox/amsterdam/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01", "Amsterdam"));
        var before = Snapshot(harness);

        var component = OpenMeetings(harness);
        component.WaitForAssertion(() => Assert.Equal(2, RowPaths(component).Count));
        // The newer of the two, so the queue's own first pick — the oldest — is
        // not what the test sees.
        await component.ClickAsync("[data-path='_inbox/meeting 2026-12-03.md']");
        await component.ClickAsync("[data-testid='brain-meetings-process']");

        component.WaitForAssertion(() =>
        {
            var picked = component.FindAll("[data-testid='brain-inbox-row']").Single(row => row.GetAttribute("aria-current") == "true");
            Assert.Equal("_inbox/meeting 2026-12-03.md", picked.GetAttribute("data-path"));
        });
        Assert.Empty(component.FindAll("[data-testid='brain-meetings']"));
        Assert.Equal(before, Snapshot(harness));
    }

    [Fact]
    public async Task A_processed_meeting_offers_no_process_meeting()
    {
        await using var harness = Brain("meetings/done.md");
        harness.WriteNote("meetings/done.md", Meeting("Done", "2026-11-20"));

        var component = OpenMeetings(harness);
        await component.ClickAsync("[data-testid='brain-meetings-chip-processed']");

        component.WaitForAssertion(() => Assert.Equal("Done", Text(component, "brain-meetings-detail-title")));
        Assert.Empty(component.FindAll("[data-testid='brain-meetings-process']"));
    }

    [Fact]
    public async Task The_life_lens_narrows_the_chips_the_customers_and_the_strip()
    {
        await using var harness = Brain();
        harness.WriteNote("_inbox/meeting 2026-12-07.md", Meeting("Work one", "2026-12-07", "Amsterdam", life: "work"));
        harness.WriteNote("_inbox/meeting 2026-12-08.md", Meeting("Work two", "2026-12-08", "Amsterdam", life: "work"));
        harness.WriteNote("_inbox/meeting 2026-12-08-2.md", Meeting("Dentist", "2026-12-08", "Family", life: "personal"));

        var component = OpenMeetings(harness);
        component.WaitForAssertion(() => Assert.Equal("· 3", Text(component, "brain-meetings-count-to-process")));

        harness.LifeLens.SetLens(BrainLifeLens.Personal);

        component.WaitForAssertion(() => Assert.Equal("· 1", Text(component, "brain-meetings-count-to-process")));
        Assert.Equal(["All customers 1", "Family 1"], Customers(component));
        Assert.Equal(1, StripCounts(component).Sum());
        Assert.Equal(["Dentist"], Texts(component, "brain-meetings-row-title"));
    }

    [Fact]
    public async Task New_meeting_writes_the_next_free_name_from_the_template_and_lists_it_under_to_process()
    {
        await using var harness = Brain();
        var first = Meeting("Kick-off", "2026-12-08", "Amsterdam");
        harness.WriteNote("_inbox/amsterdam/meeting 2026-12-08.md", first);

        var component = OpenMeetings(harness);
        await component.ClickAsync("[data-testid='brain-meetings-new']");
        Assert.Equal("2026-12-08", component.Find("[data-testid='brain-meetings-new-date'] input").GetAttribute("value"));
        Assert.Equal("true", component.Find("[data-testid='brain-meetings-new-work']").GetAttribute("aria-checked"));

        await component.InputAsync("[data-testid='brain-meetings-new-title'] input", "Follow-up");
        await component.InputAsync("[data-testid='brain-meetings-new-customer'] input", "Amsterdam");
        await component.ClickAsync("[data-testid='brain-meetings-new-save']");

        var written = Path.Combine(harness.BrainFolder, "_inbox", "amsterdam", "meeting 2026-12-08-2.md");
        component.WaitForAssertion(() => Assert.True(File.Exists(written)));
        var text = File.ReadAllText(written);
        Assert.StartsWith("# Follow-up\n", text, StringComparison.Ordinal);
        Assert.Contains("customer: Amsterdam\n", text, StringComparison.Ordinal);
        Assert.Equal(first, File.ReadAllText(Path.Combine(harness.BrainFolder, "_inbox", "amsterdam", "meeting 2026-12-08.md")));

        component.WaitForAssertion(() => Assert.Equal("Follow-up", Text(component, "brain-meetings-detail-title")));
        Assert.Equal("· 2", Text(component, "brain-meetings-count-to-process"));
    }

    [Fact]
    public async Task Process_meeting_again_re_picks_the_note_after_the_reader_picked_another_in_the_queue()
    {
        await using var harness = Brain();
        harness.WriteNote("_inbox/meeting 2026-12-03.md", Meeting("Sync", "2026-12-03"));
        harness.WriteNote("_inbox/amsterdam/meeting 2026-12-01.md", Meeting("Kick-off", "2026-12-01", "Amsterdam"));

        var component = OpenMeetings(harness);
        component.WaitForAssertion(() => Assert.Equal(2, RowPaths(component).Count));
        await component.ClickAsync("[data-path='_inbox/meeting 2026-12-03.md']");
        await component.ClickAsync("[data-testid='brain-meetings-process']");
        component.WaitForAssertion(() => Assert.Equal("_inbox/meeting 2026-12-03.md", PickedInQueue(component)));

        await component.ClickAsync("[data-testid='brain-inbox-row'][data-path='_inbox/amsterdam/meeting 2026-12-01.md']");
        component.WaitForAssertion(() => Assert.Equal("_inbox/amsterdam/meeting 2026-12-01.md", PickedInQueue(component)));

        component.FindAll(".devbook-stack__nav-item").Single(tab => tab.TextContent.Trim() == "Meetings").Click();
        component.WaitForAssertion(() => Assert.Equal(2, RowPaths(component).Count));
        await component.ClickAsync("[data-path='_inbox/meeting 2026-12-03.md']");
        await component.ClickAsync("[data-testid='brain-meetings-process']");

        component.WaitForAssertion(() => Assert.Equal("_inbox/meeting 2026-12-03.md", PickedInQueue(component)));
    }

    [Fact]
    public async Task A_failed_read_says_why_and_a_later_read_clears_it()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        var meetings = new ScriptedMeetings { ReadFailure = new IOException("The disk went away.") };
        harness.Context.Services.AddSingleton<IBrainMeetings>(meetings);

        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("Meetings", DevbookPaneBrainHarness.Tabs(component)));
        component.FindAll(".devbook-stack__nav-item").Single(tab => tab.TextContent.Trim() == "Meetings").Click();

        component.WaitForAssertion(() => Assert.Contains("The disk went away.", Text(component, "brain-meetings-error"), StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='brain-meetings-reading']"));

        meetings.ReadFailure = null;
        harness.Brain.NotifyContentChanged();

        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='brain-meetings-error']")));
    }

    [Fact]
    public async Task A_file_system_failure_in_new_meeting_shows_in_the_dialog()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.Context.Services.AddSingleton<IBrainMeetings>(new ScriptedMeetings { AddFailure = new UnauthorizedAccessException("The inbox is read-only.") });

        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("Meetings", DevbookPaneBrainHarness.Tabs(component)));
        component.FindAll(".devbook-stack__nav-item").Single(tab => tab.TextContent.Trim() == "Meetings").Click();
        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='brain-meetings-reading']")));

        await component.ClickAsync("[data-testid='brain-meetings-new']");
        await component.InputAsync("[data-testid='brain-meetings-new-title'] input", "Follow-up");
        await component.ClickAsync("[data-testid='brain-meetings-new-save']");

        component.WaitForAssertion(() => Assert.Contains("The inbox is read-only.", Text(component, "brain-meetings-new-error"), StringComparison.Ordinal));
    }

    private static string? PickedInQueue(IRenderedComponent<DevbookPane> component) =>
        component.FindAll("[data-testid='brain-inbox-row']").SingleOrDefault(row => row.GetAttribute("aria-current") == "true")?.GetAttribute("data-path");

    /// <summary>A meetings port that fails as a test tells it to.</summary>
    private sealed class ScriptedMeetings : IBrainMeetings
    {
        public Exception? ReadFailure { get; set; }

        public Exception? AddFailure { get; init; }

        public Task<IReadOnlyList<BrainMeeting>> ReadAsync(CancellationToken cancellationToken = default) =>
            ReadFailure is { } failure ? Task.FromException<IReadOnlyList<BrainMeeting>>(failure) : Task.FromResult<IReadOnlyList<BrainMeeting>>([]);

        public Task<BrainNoteWrite> AddAsync(BrainMeetingDraft draft, CancellationToken cancellationToken = default) =>
            AddFailure is { } failure ? Task.FromException<BrainNoteWrite>(failure) : Task.FromResult(BrainNoteWrite.To("_inbox/meeting.md"));
    }

    private static IReadOnlyList<string> Snapshot(DevbookPaneBrainHarness harness) =>
        [.. Directory.GetFiles(harness.BrainFolder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => file + "\n" + File.ReadAllText(file))];
}
