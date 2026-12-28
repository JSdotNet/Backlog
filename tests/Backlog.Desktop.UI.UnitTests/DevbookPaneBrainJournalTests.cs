using Backlog.Modules.Brain.UI;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Brain's Journal on the desktop (local ADR 0092 §15,
/// <c>.devbook/domain/brain/features.md#journal</c>): the Journal collection tab is
/// the journal's own view — a days list where the chapter tree would be, today
/// first — whose entry box appends a timed line tagged with the lens's life, a
/// → task toggle making it a task; Ctrl+J opens a box anywhere that appends to the
/// same file; and Send to Inbox now sends the day's task lines and marks them sent.
/// </summary>
public sealed class DevbookPaneBrainJournalTests
{
    private const string Conventions = """
        ## Areas

        - Projects — `projects`

        ## Collections

        | Collection | Type | Dated |
        |---|---|---|
        | Journal | `journal` | yes |
        """;

    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 12, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_journal_tab_opens_on_today_with_its_days_list_instead_of_the_tree()
    {
        await using var harness = Create(out _);
        harness.WriteNote("journal/2026/11/2026-11-27.md", "# 27\n\n- 08:00 One\n- 09:00 Two\n");

        var component = OpenJournal(harness);

        component.WaitForAssertion(() =>
        {
            Assert.Equal("Monday 30 November", component.Find("[data-testid='brain-journal-title']").TextContent.Trim());
            Assert.Equal("journal/2026/11/2026-11-30.md", component.Find("[data-testid='brain-journal-path']").TextContent.Trim());
            Assert.Equal(
                [("Mon 30 · today", "0"), ("Fri 27", "2")],
                component.FindAll(".brain-journal__day").Select(day => (day.Children[0].TextContent.Trim(), day.Children[1].TextContent.Trim())));
            Assert.Empty(component.FindAll(".devbook-stack__menu-column"));
        });
    }

    [Fact]
    public async Task An_open_journal_on_today_turns_the_day_at_midnight()
    {
        await using var harness = Create(out _, out var clock);
        harness.WriteNote("journal/2026/12/2026-12-01.md", "# 1\n\n- 00:05 Still up\n");
        var component = OpenJournal(harness);
        component.WaitForAssertion(() => Assert.Equal("Monday 30 November", component.Find("[data-testid='brain-journal-title']").TextContent.Trim()));
        // The title draws before the first read ends; Tuesday's day in the list draws after it.
        component.WaitForAssertion(() => component.Find("[data-testid='brain-journal-day-2026-12-01']"));

        clock.SetUtcNow(new DateTimeOffset(2026, 12, 1, 0, 6, 0, TimeSpan.Zero));

        component.WaitForAssertion(() =>
        {
            Assert.Equal("Tuesday 1 December", component.Find("[data-testid='brain-journal-title']").TextContent.Trim());
            Assert.Equal("journal/2026/12/2026-12-01.md", component.Find("[data-testid='brain-journal-path']").TextContent.Trim());
            Assert.StartsWith("Still up", Assert.Single(component.FindAll(".brain-journal__text")).TextContent.Trim(), StringComparison.Ordinal);
            Assert.NotEmpty(component.FindAll("[data-testid='brain-journal-entry']"));
        });
    }

    [Fact]
    public async Task The_day_turns_at_midnight_even_when_midnight_passes_while_the_first_read_still_runs()
    {
        HeldJournal? journal = null;
        await using var harness = Create(out _, out var clock, store => journal = new HeldJournal(store));
        harness.WriteNote("journal/2026/12/2026-12-01.md", "# 1\n\n- 00:05 Still up\n");
        var component = OpenJournal(harness);
        component.WaitForAssertion(() => Assert.Equal("Monday 30 November", component.Find("[data-testid='brain-journal-title']").TextContent.Trim()));

        clock.SetUtcNow(new DateTimeOffset(2026, 12, 1, 0, 6, 0, TimeSpan.Zero));
        journal!.Release();

        component.WaitForAssertion(() =>
        {
            Assert.Equal("Tuesday 1 December", component.Find("[data-testid='brain-journal-title']").TextContent.Trim());
            Assert.Equal("journal/2026/12/2026-12-01.md", component.Find("[data-testid='brain-journal-path']").TextContent.Trim());
        });
    }

    [Fact]
    public async Task A_past_day_picked_by_hand_stays_past_midnight_and_the_list_names_the_new_today()
    {
        await using var harness = Create(out _, out var clock);
        harness.WriteNote("journal/2026/11/2026-11-27.md", "# 27\n\n- 08:00 One\n");
        var component = OpenJournal(harness);
        component.WaitForAssertion(() => component.Find("[data-testid='brain-journal-day-2026-11-27']"));
        component.Find("[data-testid='brain-journal-day-2026-11-27']").Click();
        component.WaitForAssertion(() => Assert.Equal("Friday 27 November", component.Find("[data-testid='brain-journal-title']").TextContent.Trim()));

        clock.SetUtcNow(new DateTimeOffset(2026, 12, 1, 0, 6, 0, TimeSpan.Zero));

        component.WaitForAssertion(() =>
        {
            Assert.Equal("Friday 27 November", component.Find("[data-testid='brain-journal-title']").TextContent.Trim());
            Assert.Equal(
                ["Tue 1 · today", "Fri 27"],
                component.FindAll(".brain-journal__day").Select(day => day.Children[0].TextContent.Trim()));
        });
    }

    [Fact]
    public async Task A_phone_line_with_a_photo_reads_phone_photo_and_shows_its_words_only()
    {
        await using var harness = Create(out _);
        harness.WriteNote(
            "journal/2026/11/2026-11-30.md",
            "# 30\n\n- 07:40 Slept badly #personal #phone\n- 12:30 Lunch walk #work #phone ![](att/2026-11-30-1230.jpg)\n");

        var component = OpenJournal(harness);

        component.WaitForAssertion(() =>
        {
            Assert.Equal(
                ["· phone", "· phone, photo"],
                component.FindAll(".brain-journal__source").Select(source => source.TextContent.Trim()));
            Assert.StartsWith("Lunch walk", component.FindAll(".brain-journal__text")[1].TextContent.Trim(), StringComparison.Ordinal);
            Assert.DoesNotContain("att/", component.FindAll(".brain-journal__text")[1].TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Enter_appends_a_timed_line_tagged_with_the_lens_and_the_task_toggle_makes_it_a_task()
    {
        await using var harness = Create(out _);
        harness.LifeLens.SetLens(BrainLifeLens.Work);
        var component = OpenJournal(harness);
        component.WaitForAssertion(() => component.Find("[data-testid='brain-journal-entry']"));

        // Each gesture found and dispatched in one turn of the renderer: the first line's file
        // change re-reads the day and redraws the entry, and a gesture aimed at the entry as
        // drawn before that redraw is dropped, so the second line was never written.
        await component.InputAsync("[data-testid='brain-journal-entry-text'] input", "Standup: demo moved");
        await component.SubmitAsync("[data-testid='brain-journal-entry']");
        component.WaitForAssertion(() => Assert.Single(component.FindAll(".brain-journal__line")));

        await component.ClickAsync("[data-testid='brain-journal-entry-task']");
        await component.InputAsync("[data-testid='brain-journal-entry-text'] input", "Ask Amsterdam");
        await component.SubmitAsync("[data-testid='brain-journal-entry']");

        component.WaitForAssertion(() =>
        {
            Assert.Equal(2, component.FindAll(".brain-journal__line").Count);
            Assert.Equal(["Work", "Work"], component.FindAll(".brain-journal__life").Select(life => life.TextContent.Trim()));
            Assert.Equal("→ task", Assert.Single(component.FindAll(".brain-journal__task")).TextContent.Trim());
            Assert.All(component.FindAll(".brain-journal__source"), source => Assert.Equal("· desktop", source.TextContent.Trim()));
        });
        var text = File.ReadAllText(Path.Combine(harness.BrainFolder, "journal", "2026", "11", "2026-11-30.md"));
        Assert.EndsWith("- 09:12 Standup: demo moved #work\n- 09:12 [ ] Ask Amsterdam #work\n", text, StringComparison.Ordinal);
        Assert.Contains("date: 2026-11-30", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_read_that_started_before_an_entry_does_not_take_the_entry_off_the_view()
    {
        SlowFirstReadJournal? journal = null;
        await using var harness = Create(out _, out _, store => journal = new SlowFirstReadJournal(store));
        var component = OpenJournal(harness);
        component.WaitForAssertion(() => component.Find("[data-testid='brain-journal-entry']"));

        await component.InputAsync("[data-testid='brain-journal-entry-text'] input", "Standup: demo moved");
        await component.SubmitAsync("[data-testid='brain-journal-entry']");
        Assert.Single(component.FindAll(".brain-journal__line"));

        // The first read lands now, with the day as it was before the entry; the view's
        // opening finishes and draws once more.
        var before = component.RenderCount;
        journal!.Release();
        component.WaitForAssertion(() => Assert.True(component.RenderCount > before));

        Assert.Single(component.FindAll(".brain-journal__line"));
    }

    [Fact]
    public async Task Send_to_inbox_now_sends_the_task_lines_and_marks_them_sent()
    {
        await using var harness = Create(out var captures);
        harness.WriteNote("journal/2026/11/2026-11-30.md", "# 30\n\n- 08:00 Plain\n- 09:00 [ ] Buy a hinge\n");
        var component = OpenJournal(harness);
        component.WaitForAssertion(() => Assert.Contains("1 line is marked", component.Find("[data-testid='brain-journal-open-tasks']").TextContent, StringComparison.Ordinal));

        component.Find("[data-testid='brain-journal-send-now']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.Equal("Sent 1 task line to the Inbox.", component.Find("[data-testid='brain-journal-send-status']").TextContent.Trim());
            Assert.Equal("→ sent to Inbox", component.Find("[data-testid='brain-journal-task-4']").TextContent.Trim());
        });
        Assert.Equal(["Buy a hinge"], captures);
        Assert.Equal("# 30\n\n- 08:00 Plain\n- 09:00 [>] Buy a hinge\n", File.ReadAllText(Path.Combine(harness.BrainFolder, "journal", "2026", "11", "2026-11-30.md")));
    }

    [Fact]
    public async Task Ctrl_j_opens_a_box_that_appends_to_today_without_leaving_the_screen()
    {
        await using var harness = Create(out _);
        var component = harness.Context.Render<BrainQuickJot>();
        harness.Context.JSInterop.VerifyInvoke("backlogCtrlShortcuts.register");
        Assert.Empty(component.FindAll("[data-testid='brain-quick-jot-text']"));

        await component.InvokeAsync(() => component.Instance.OnCtrlShortcutAsync("j"));
        component.WaitForAssertion(() => component.Find("[data-testid='brain-quick-jot-text']"));
        component.Find("[data-testid='brain-quick-jot-text'] input").Input("Cat flap stuck");
        component.Find("[data-testid='brain-quick-jot-task']").Click();
        component.Find(".brain-quick-jot__form").Submit();

        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='brain-quick-jot-text']")));
        Assert.EndsWith(
            "- 09:12 [ ] Cat flap stuck\n",
            File.ReadAllText(Path.Combine(harness.BrainFolder, "journal", "2026", "11", "2026-11-30.md")),
            StringComparison.Ordinal);
    }

    /// <summary>The box can be drawn again while its window closes, when the window's services can no
    /// longer be asked for anything. The day and the life it names still move.</summary>
    [Fact]
    public async Task An_open_jot_box_still_redraws_once_the_windows_services_are_gone()
    {
        await using var harness = Create(out _, out var clock);
        var window = new ClosingWindow();
        window.Add<IBrainJournal>(harness.Context.Services, new BrainJournalStore(harness.Brain, (_, _, _) => Task.FromResult<string?>(null)));
        window.Add<IBrainLifeLensChoice>(harness.Context.Services, harness.LifeLens);
        window.Add<TimeProvider>(harness.Context.Services, clock);
        var component = harness.Context.Render<BrainQuickJot>();
        await component.InvokeAsync(() => component.Instance.OnCtrlShortcutAsync("j"));
        component.WaitForAssertion(() => Assert.Contains(
            "Appended to journal/2026/11/2026-11-30.md.", component.Find("[data-testid='brain-quick-jot']").TextContent, StringComparison.Ordinal));

        window.Close();
        clock.SetUtcNow(Now.AddDays(1));
        harness.LifeLens.SetLens(BrainLifeLens.Work);
        component.Render();

        Assert.Contains(
            "Appended to journal/2026/12/2026-12-01.md, tagged #work.", component.Find("[data-testid='brain-quick-jot']").TextContent, StringComparison.Ordinal);
        await ClosingWindow.AssertNoRedrawFailedAsync(harness.Context);
    }

    private static DevbookPaneBrainHarness Create(out List<string> captures) => Create(out captures, out _);

    private static DevbookPaneBrainHarness Create(out List<string> captures, out FakeTimeProvider time, Func<IBrainJournal, IBrainJournal>? wrap = null)
    {
        var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, Conventions);
        harness.WriteNote("projects/launch.md", "# Launch\n");

        var clock = new FakeTimeProvider(Now);
        clock.SetLocalTimeZone(TimeZoneInfo.Utc);
        time = clock;
        var sent = new List<string>();
        captures = sent;
        harness.Context.Services.AddSingleton<TimeProvider>(clock);
        harness.Context.Services.AddSingleton<IBrainJournalSchedule>(new BrainJournalSchedule(store: null));
        IBrainJournal journal = new BrainJournalStore(harness.Brain, (title, _, _) =>
        {
            sent.Add(title);
            return Task.FromResult<string?>(null);
        });
        harness.Context.Services.AddSingleton(wrap is null ? journal : wrap(journal));
        return harness;
    }

    private static IRenderedComponent<DevbookPane> OpenJournal(DevbookPaneBrainHarness harness)
    {
        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("Journal", DevbookPaneBrainHarness.Tabs(component)));
        component.FindAll(".devbook-stack__nav-item").Single(tab => tab.TextContent.Trim() == "Journal").Click();
        component.WaitForAssertion(() => component.Find("[data-testid='brain-journal']"));
        return component;
    }

    /// <summary>The real journal, its reads held until <see cref="Release"/>: the
    /// view's first read is still running when the clock moves.</summary>
    private sealed class HeldJournal(IBrainJournal inner) : IBrainJournal
    {
        private readonly ManualResetEventSlim _released = new();

        public bool Available => inner.Available;

        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public void Release() => _released.Set();

        public IReadOnlyList<BrainJournalDay> Days()
        {
            _released.Wait(TestContext.Current.CancellationToken);
            return inner.Days();
        }

        public (IReadOnlyList<BrainJournalLine> Lines, string? Markdown) ReadDay(DateOnly day)
        {
            _released.Wait(TestContext.Current.CancellationToken);
            return inner.ReadDay(day);
        }

        public Task<BrainJournalAppend> AppendAsync(BrainJournalEntry entry, CancellationToken cancellationToken = default) =>
            inner.AppendAsync(entry, cancellationToken);

        public Task<BrainJournalAppend> AppendLinesAsync(DateOnly day, string lines, CancellationToken cancellationToken = default) =>
            inner.AppendLinesAsync(day, lines, cancellationToken);

        public Task<BrainJournalSend> SendTasksToInboxAsync(DateOnly through, CancellationToken cancellationToken = default) =>
            inner.SendTasksToInboxAsync(through, cancellationToken);
    }

    /// <summary>The real journal, whose first read takes the day as it is and then answers
    /// only on <see cref="Release"/>: a read that started before an entry and lands after
    /// it. It raises no change, so only the view's own reads redraw it.</summary>
    private sealed class SlowFirstReadJournal(IBrainJournal inner) : IBrainJournal
    {
        private readonly ManualResetEventSlim _released = new();
        private IReadOnlyList<BrainJournalDay>? _firstDays;
        private int _reads;

        public bool Available => inner.Available;

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public void Release() => _released.Set();

        public IReadOnlyList<BrainJournalDay> Days()
        {
            if (Interlocked.Exchange(ref _firstDays, null) is { } taken) return taken;
            return inner.Days();
        }

        public (IReadOnlyList<BrainJournalLine> Lines, string? Markdown) ReadDay(DateOnly day)
        {
            if (Interlocked.Increment(ref _reads) > 1) return inner.ReadDay(day);

            var taken = inner.ReadDay(day);
            _firstDays = inner.Days();
            _released.Wait(TestContext.Current.CancellationToken);
            return taken;
        }

        public Task<BrainJournalAppend> AppendAsync(BrainJournalEntry entry, CancellationToken cancellationToken = default) =>
            inner.AppendAsync(entry, cancellationToken);

        public Task<BrainJournalAppend> AppendLinesAsync(DateOnly day, string lines, CancellationToken cancellationToken = default) =>
            inner.AppendLinesAsync(day, lines, cancellationToken);

        public Task<BrainJournalSend> SendTasksToInboxAsync(DateOnly through, CancellationToken cancellationToken = default) =>
            inner.SendTasksToInboxAsync(through, cancellationToken);
    }
}
