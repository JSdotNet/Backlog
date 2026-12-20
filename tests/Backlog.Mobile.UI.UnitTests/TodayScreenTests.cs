using AngleSharp.Dom;

using Backlog.Mobile.UI.Components;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// Today, as a person meets it when the app opens: the date, how far through the
/// day they are, and My Day as one open list — plans first, then timed tasks by their
/// start and the untimed after them — closed by the add field, with Done today below.
/// Each row ticks itself off through the phone's task edits and opens the task's own
/// page (<c>.devbook/domain/work/features.task.md#my-day</c>).
/// </summary>
public sealed class TodayScreenTests
{
    /// <summary>Wednesday 7 October, ten in the morning, on a phone whose local
    /// zone is UTC — the fake clock's.</summary>
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 10, 7);

    [Fact]
    public void The_screen_names_the_day_and_with_nothing_picked_still_offers_the_add_field()
    {
        var tasks = new ScriptedTaskService(TestTasks.Task("Picked yesterday", Now, inMyDayOn: Today.AddDays(-1)));
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open("");

        // Today's own pull, and the one the shell makes for Goals so the Stand-up tab can show.
        app.WaitForAssertion(() => Assert.Equal(2, tasks.Pulls));

        // "Wednesday 7 October" on an English phone; the phone's own culture
        // names the day, so the expectation is built the same way.
        Assert.Equal(
            Now.ToString("dddd d MMMM", System.Globalization.CultureInfo.CurrentCulture),
            app.Find("[data-testid='today-date']").TextContent);
        Assert.Equal("Today", app.Find("h1").TextContent);

        var empty = app.Find("[data-testid='tasks-empty']");
        Assert.Contains("Nothing picked for today", empty.TextContent);
        Assert.DoesNotContain("capture button", empty.TextContent, StringComparison.Ordinal);
        Assert.Empty(app.FindAll("[data-testid='today-progress']"));
        Assert.Empty(app.FindAll("[data-testid='today-open']"));

        // The add field is there on an empty day too, and nothing floats over the page.
        Assert.Equal("Add a task for today", AddField(app).GetAttribute("aria-label"));
        Assert.Empty(app.FindAll("[data-testid='today-capture']"));
        Assert.Empty(app.FindAll("[data-testid='tasks-read-only']"));
    }

    [Fact]
    public void My_Day_is_one_open_list_timed_by_start_then_untimed_with_done_below()
    {
        var current = Timed(TestTasks.Task("Write sync conflict tests", Now, inMyDayOn: Today), "09:45", 45);
        var afternoon = Timed(TestTasks.Task("Plan sprint goals", Now, inMyDayOn: Today), "14:00", 30);
        var missed = Timed(TestTasks.Task("Stand-up", Now, inMyDayOn: Today), "08:00", 15);
        var rankedFirst = TestTasks.Task("Reply to the design feedback", Now, inMyDayOn: Today, priority: "low", order: 0);
        var rankedSecond = TestTasks.Task("Book the offsite venue", Now, inMyDayOn: Today, priority: "high", order: 1);
        var ticked = Ticked(TestTasks.Task("Triage the inbox", Now, inMyDayOn: Today, status: "done"));
        var yesterday = TestTasks.Task("Picked yesterday", Now, inMyDayOn: Today.AddDays(-1));
        var archived = TestTasks.Task("Archived", Now, inMyDayOn: Today, status: "archived");

        var tasks = new ScriptedTaskService(rankedSecond, afternoon, ticked, current, rankedFirst, missed, yesterday, archived);
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open("");

        app.WaitForAssertion(() =>
        {
            Assert.Equal(
                ["Stand-up", "Write sync conflict tests", "Plan sprint goals", "Reply to the design feedback", "Book the offsite venue"],
                Titles(app, "open"));
            Assert.Equal(["08:00–08:15", "09:45–10:30", "14:00–14:30"], Metas(app, "open"));
            Assert.Equal(["Triage the inbox"], Titles(app, "done"));

            Assert.Equal("1 of 6 done", app.Find("[data-testid='today-progress-label']").TextContent.Trim());
            var bar = app.Find("[data-testid='today-progress'] [role='progressbar']");
            Assert.Equal("6", bar.GetAttribute("aria-valuemax"));
            Assert.Equal("1", bar.GetAttribute("aria-valuenow"));
        });

        // One list, no headings over it: Done today is the only group left.
        Assert.Equal(["Done today"], app.FindAll("[data-testid='today'] h2").Select(heading => heading.TextContent));
        Assert.Empty(app.FindAll("[data-testid='today-card']"));
        Assert.Empty(app.FindAll("[data-testid='today-agenda']"));
        Assert.Empty(app.FindAll("[data-testid='today-anytime']"));

        // The add field closes the open list, above Done today.
        var markup = app.Markup;
        var open = markup.IndexOf("data-testid=\"today-open\"", StringComparison.Ordinal);
        var add = markup.IndexOf("data-testid=\"today-add\"", StringComparison.Ordinal);
        var done = markup.IndexOf("data-testid=\"today-done\"", StringComparison.Ordinal);
        Assert.True(open >= 0 && open < add && add < done, "the list, then the add field, then Done today");

        Assert.DoesNotContain("Picked yesterday", app.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Archived", app.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Enter_adds_the_words_as_a_task_for_today_at_the_time_they_name_and_clears_the_field()
    {
        var tasks = new ScriptedTaskService(TestTasks.Task("Reply to the design feedback", Now, inMyDayOn: Today));
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open("");

        app.WaitForAssertion(() => Assert.Equal(["Reply to the design feedback"], Titles(app, "open")));

        // Offline from here, so the add waits in the outbox where it can be seen.
        tasks.State = InboxServiceState.Unreachable;

        AddField(app).Input("Call Kim at 3pm");
        AddField(app).KeyDown(new KeyboardEventArgs { Key = "Enter" });

        app.WaitForAssertion(() =>
        {
            // Timed, so it sits before the untimed task, with its block as its meta.
            Assert.Equal(["Call Kim", "Reply to the design feedback"], Titles(app, "open"));
            Assert.Equal(["15:00–15:30"], Metas(app, "open"));

            var added = Row(app, "Call Kim");
            Assert.Equal("true", added.GetAttribute("data-waiting"));
            Assert.NotNull(added.QuerySelector("[data-testid='task-waiting']"));

            Assert.Equal(string.Empty, AddField(app).GetAttribute("value") ?? string.Empty);
        });

        var row = host.Service<Backlog.Mobile.UI.Tasks.TaskViewProjection>().Day(Today).Single(day => day.Task.Title == "Call Kim");
        Assert.Equal("15:00", row.Task.AgendaAt);
        Assert.Equal(30, row.Task.AgendaMinutes);
        Assert.Equal("task", Assert.Single(host.Outbox.Entries).Kind);
    }

    [Fact]
    public void Words_with_no_time_add_an_untimed_task_and_blank_words_or_other_keys_add_nothing()
    {
        var tasks = new ScriptedTaskService();
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open("");

        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='tasks-empty']")));
        tasks.State = InboxServiceState.Unreachable;

        AddField(app).Input("   ");
        AddField(app).KeyDown(new KeyboardEventArgs { Key = "Enter" });
        AddField(app).Input("Buy 3 apples");
        AddField(app).KeyDown(new KeyboardEventArgs { Key = "a" });

        Assert.Empty(host.Outbox.Entries);
        Assert.NotNull(app.Find("[data-testid='tasks-empty']"));

        AddField(app).KeyDown(new KeyboardEventArgs { Key = "Enter" });

        app.WaitForAssertion(() =>
        {
            Assert.Equal(["Buy 3 apples"], Titles(app, "open"));
            Assert.Empty(Metas(app, "open"));
        });
        Assert.Single(host.Outbox.Entries);
    }

    [Fact]
    public void Dictation_appends_to_the_words_and_is_not_offered_where_the_phone_cannot_dictate()
    {
        using var deaf = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: new ScriptedTaskService());
        var without = deaf.Open("");
        without.WaitForAssertion(() => Assert.NotNull(without.Find("[data-testid='today-add-field']")));
        Assert.Empty(without.FindAll("[data-testid='today-add-dictate']"));

        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: new ScriptedTaskService());
        host.Speech.Supported = true;
        var app = host.Open("");

        AddField(app).Input("Call Kim");
        app.WaitForAssertion(() => Assert.Equal("Dictate a task", app.Find("[data-testid='today-add-dictate']").GetAttribute("aria-label")));
        app.Find("[data-testid='today-add-dictate']").Click();
        app.WaitForAssertion(() => Assert.True(host.Speech.IsListening));

        host.Speech.Complete(SpeechTranscript.Heard("at 3pm"));

        app.WaitForAssertion(() => Assert.Equal("Call Kim at 3pm", AddField(app).GetAttribute("value")));

        // Dictation fills the field; Enter still adds.
        Assert.Empty(host.Outbox.Entries);
    }

    [Fact]
    public void Ticking_a_row_moves_it_to_done_and_queues_the_edit_and_unticking_brings_it_back()
    {
        var id = Guid.CreateVersion7();
        var tasks = new ScriptedTaskService(
            TestTasks.Task("Reply to the design feedback", Now, inMyDayOn: Today, id: id, order: 0),
            TestTasks.Task("Book the offsite venue", Now, inMyDayOn: Today, order: 1));
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open("");

        app.WaitForAssertion(() => Assert.Equal(2, Titles(app, "open").Count));

        // Offline from here, so each edit waits in the outbox where it can be seen.
        tasks.State = InboxServiceState.Unreachable;

        var row = Row(app, "Reply to the design feedback");
        Assert.Equal($"tasks/{id}", row.QuerySelector("[data-testid='task-row-open']")!.GetAttribute("href"));
        Assert.Equal("Mark done: Reply to the design feedback", row.QuerySelector("[data-testid='task-row-tick']")!.GetAttribute("aria-label"));

        app.Find("[data-testid='today-open'] [data-testid='task-row-tick']").Click();

        app.WaitForAssertion(() =>
        {
            Assert.Equal(["Reply to the design feedback"], Titles(app, "done"));
            Assert.Equal(["Book the offsite venue"], Titles(app, "open"));
            Assert.Equal("1 of 2 done", app.Find("[data-testid='today-progress-label']").TextContent.Trim());

            var done = Row(app, "Reply to the design feedback");
            Assert.Equal("true", done.GetAttribute("data-done"));
            Assert.Equal("true", done.GetAttribute("data-waiting"));
            Assert.NotNull(done.QuerySelector("[data-testid='task-waiting']"));
        });

        var ticked = host.Service<Backlog.Mobile.UI.Tasks.TaskViewProjection>().Find(id)!;
        Assert.Equal(Today, ticked.Task.CompletedOn);
        Assert.Equal("task", Assert.Single(host.Outbox.Entries).Kind);

        app.Find("[data-testid='today-done'] [data-testid='task-row-tick']").Click();

        app.WaitForAssertion(() =>
        {
            Assert.Empty(app.FindAll("[data-testid='today-done']"));
            Assert.Equal(["Reply to the design feedback", "Book the offsite venue"], Titles(app, "open"));
            Assert.Equal("0 of 2 done", app.Find("[data-testid='today-progress-label']").TextContent.Trim());
        });

        Assert.Null(host.Service<Backlog.Mobile.UI.Tasks.TaskViewProjection>().Find(id)!.Task.CompletedOn);
        Assert.Equal(2, host.Outbox.Entries.Count);
    }

    [Fact]
    public void A_desktop_edit_and_delete_reach_the_phone_on_the_next_refresh()
    {
        var id = Guid.CreateVersion7();
        var tasks = new ScriptedTaskService(TestTasks.Task("Call the venue", Now, inMyDayOn: Today, id: id));
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open("");

        app.WaitForAssertion(() => Assert.Equal(["Call the venue"], Titles(app, "open")));

        tasks.Append(TestTasks.Task("Call the venue about parking", Now.AddMinutes(1), inMyDayOn: Today, id: id));
        app.Find("[data-testid='tasks-refresh']").Click();
        app.WaitForAssertion(() => Assert.Equal(["Call the venue about parking"], Titles(app, "open")));

        tasks.Append(TestTasks.Task("Call the venue about parking", Now.AddMinutes(2), inMyDayOn: Today, id: id, deletedAt: Now.AddMinutes(2)));
        app.Find("[data-testid='tasks-refresh']").Click();
        app.WaitForAssertion(() => Assert.NotNull(app.Find("[data-testid='tasks-empty']")));
    }

    [Fact]
    public void When_sync_cannot_be_reached_the_day_stays_on_screen_and_says_so()
    {
        var tasks = new ScriptedTaskService { State = InboxServiceState.Unreachable };
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open("");

        app.WaitForAssertion(() => Assert.Contains(
            "Cloud sync can't be reached.",
            app.Find("[data-testid='tasks-pull-notice']").TextContent,
            StringComparison.Ordinal));
    }

    /// <summary>Local ADR 0097 §15: a plan in today's My Day is one line at the head of the
    /// open list — name, done of total and run state — under no heading of its own, and
    /// none of its entries is listed under it. The day's progress still counts the tasks
    /// alone.</summary>
    [Fact]
    public void A_plan_on_today_is_one_line_heading_the_open_list_without_its_entries()
    {
        var picked = TestTasks.Task("Reply to the design feedback", Now, inMyDayOn: Today);
        var charcoal = TestTasks.Task("Buy charcoal", Now, status: "in_progress", tags: ["+lets-bbq"]);
        var invites = Ticked(TestTasks.Task("Send invites", Now, status: "done", tags: ["+lets-bbq"]));
        var tasks = new ScriptedTaskService(RoadmapPlan(("lets-bbq", Today), ("not-today", Today.AddDays(-1))), picked, charcoal, invites);
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open("");

        app.WaitForAssertion(() =>
        {
            var line = app.Find("[data-testid='today-open'] [data-testid='today-plan']");
            Assert.Equal("lets-bbq", line.QuerySelector("[data-testid='today-plan-name']")!.TextContent);
            Assert.Equal("1 of 2 done", line.QuerySelector("[data-testid='today-plan-progress']")!.TextContent);
            Assert.Equal("In progress", line.QuerySelector("[data-testid='today-plan-state']")!.TextContent);
            Assert.Equal("lets-bbq, 1 of 2 done, In progress", line.GetAttribute("aria-label"));
        });

        Assert.Single(app.FindAll("[data-testid='today-plan']"));
        Assert.DoesNotContain("Buy charcoal", app.Markup, StringComparison.Ordinal);
        Assert.Equal(["Reply to the design feedback"], Titles(app, "open"));
        Assert.Equal("0 of 1 done", app.Find("[data-testid='today-progress-label']").TextContent.Trim());

        // The plan line comes first in the one list, and has no heading over it.
        var items = app.FindAll("[data-testid='today-open'] > li");
        Assert.Equal("today-plan", items[0].GetAttribute("data-testid"));
        Assert.NotNull(items[1].QuerySelector("[data-testid='task-row']"));
        Assert.DoesNotContain("Plans today", app.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_day_with_only_a_plan_shows_the_plan_and_not_the_empty_state()
    {
        var tasks = new ScriptedTaskService(RoadmapPlan(("lets-bbq", Today)));
        using var host = ShellHost.Paired(clock: new FakeTimeProvider(Now), tasks: tasks);
        var app = host.Open("");

        app.WaitForAssertion(() => Assert.Equal(
            "lets-bbq",
            app.Find("[data-testid='today-plan-name']").TextContent));

        Assert.Empty(app.FindAll("[data-testid='tasks-empty']"));
        Assert.Empty(app.FindAll("[data-testid='today-progress']"));
        Assert.Empty(app.FindAll("[data-testid='today-plan-state']"));
    }

    private static TaskChange RoadmapPlan(params (string Tag, DateOnly On)[] plans)
    {
        var items = string.Join(",", plans.Select(plan =>
            $$"""{"id":"{{Guid.NewGuid()}}","title":"{{plan.Tag}}","tag":"{{plan.Tag}}","myDayOn":"{{plan.On:yyyy-MM-dd}}"}"""));

        return TestTasks.Task(
            "Roadmap plan",
            Now,
            type: "roadmap-plan",
            id: Guid.Parse("7c1a0b52-3d4e-4f6a-9b8c-0d1e2f3a4b01"),
            contentMd: $$"""{"version":1,"items":[{{items}}]}""");
    }

    private static TaskChange Timed(TaskChange change, string at, int minutes) =>
        change with { Task = change.Task with { AgendaAt = at, AgendaMinutes = minutes } };

    private static TaskChange Ticked(TaskChange change) =>
        change with { Task = change.Task with { CompletedOn = Today } };

    private static List<string> Titles(IRenderedComponent<Routes> app, string group) =>
        [.. app.FindAll($"[data-testid='today-{group}'] [data-testid='task-row-title']").Select(title => title.TextContent)];

    private static List<string> Metas(IRenderedComponent<Routes> app, string group) =>
        [.. app.FindAll($"[data-testid='today-{group}'] [data-testid='task-row-meta']").Select(meta => meta.TextContent)];

    private static IElement AddField(IRenderedComponent<Routes> app) =>
        app.Find("[data-testid='today-add-field']");

    private static IElement Row(IRenderedComponent<Routes> app, string title) =>
        app.FindAll("[data-testid='task-row']")
            .Single(row => row.QuerySelector("[data-testid='task-row-title']")!.TextContent == title);
}
