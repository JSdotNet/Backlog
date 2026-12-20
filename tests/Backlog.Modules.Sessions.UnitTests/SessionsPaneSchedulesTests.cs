using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sessions.UI;
using Backlog.Tests;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// The Schedules page inside the Sessions takeover (local ADR 0094 §14): the header's
/// button and its badge, the page read from the schedule register against the session
/// records, the breadcrumb back to the list with its filters and selection as they were,
/// and Open run, which comes back to the list on the run's session.
/// </summary>
public sealed class SessionsPaneSchedulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 11, 7, 12, 0, TimeSpan.Zero);

    private static ScheduledRunReport Report(string schedule, string session, ScheduledRunEvent @event, IReadOnlyList<string>? needsYou = null, string? heldBy = null) =>
        new(schedule, schedule == "issue-sweep" ? "Issue sweep" : "Weekly update", "JSdotNet/Backlog", "0 * * * *", session, @event, NeedsYou: needsYou, HeldBy: heldBy);

    /// <summary>The weekly update needs the person, and the issue sweep is held by its
    /// Friday run; both ran an hour ago, against an hourly cron, so neither reads Missed.</summary>
    private static async Task<InMemoryScheduleRegister> RegisterAsync()
    {
        var register = new InMemoryScheduleRegister();
        // Within ten minutes of now, so no zone's hourly due time has passed its grace.
        var at = Now.AddMinutes(-6);

        await register.RecordAsync(Report("weekly-update", "sun-run", ScheduledRunEvent.Started), at);
        await register.RecordAsync(Report("weekly-update", "sun-run", ScheduledRunEvent.Finished, needsYou: ["Review two pull requests"]), at.AddMinutes(5));
        await register.RecordAsync(Report("issue-sweep", "fri-run", ScheduledRunEvent.Started), at.AddMinutes(-10));
        await register.RecordAsync(Report("issue-sweep", "fri-run", ScheduledRunEvent.Finished, needsYou: ["Answer the proposals"]), at.AddMinutes(-5));
        await register.RecordAsync(Report("issue-sweep", "tue-run", ScheduledRunEvent.Started), at.AddMinutes(1));
        await register.RecordAsync(Report("issue-sweep", "tue-run", ScheduledRunEvent.Skipped, heldBy: "fri-run"), at.AddMinutes(2));

        return register;
    }

    private static AgentSession Session(string id, AgentSessionState state, int minutesAgo, bool archived = false) =>
        new(
            Id: id,
            Kind: AgentSessionKind.Claude,
            EnvironmentId: "tower",
            Environment: "DEV-TOWER",
            Title: $"Session {id}",
            WorkingFolder: $@"D:\Repos\Backlog\.claude\worktrees\{id}",
            Repository: "JSdotNet/Backlog",
            Branch: "main",
            StartedAt: Now.AddMinutes(-minutesAgo - 10),
            LastActivityAt: Now.AddMinutes(-minutesAgo),
            State: state,
            TurnCount: 4,
            Origin: AgentSessionOrigin.Local)
        {
            Archived = archived,
        };

    private static BunitContext Context(IScheduleRegister? register, params AgentSession[] sessions)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton<IAgentSessionSource>(new StubSessionSource(sessions));
        context.Services.AddSingleton<IDeliveryRunSource>(new SessionsPaneTests.StubRunSource([], []));
        context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        if (register is not null) context.Services.AddSingleton(register);

        return context;
    }

    private static readonly AgentSession[] Sample =
    [
        Session("running-1", AgentSessionState.Running, 1),
        Session("running-2", AgentSessionState.Running, 2),
        Session("sun-run", AgentSessionState.Finished, 40),
        Session("fri-run", AgentSessionState.Finished, 60),
    ];

    [Fact]
    public async Task The_header_offers_Schedules_with_a_badge_counting_the_schedules_that_need_the_person()
    {
        using var context = Context(await RegisterAsync(), Sample);
        var pane = context.Render<SessionsPane>();

        pane.WaitForAssertion(() =>
        {
            var button = pane.Find("[data-testid='sessions-open-schedules']");
            Assert.StartsWith("Schedules", button.TextContent.Trim(), StringComparison.Ordinal);
            Assert.StartsWith("2", button.QuerySelector("[data-testid='sessions-schedules-badge']")!.TextContent.Trim(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void No_schedule_register_leaves_the_button_without_a_badge_and_the_page_empty()
    {
        using var context = Context(null, Sample);
        var pane = context.Render<SessionsPane>();

        pane.WaitForElement("[data-testid='sessions-row']");
        Assert.Empty(pane.FindAll("[data-testid='sessions-schedules-badge']"));

        pane.Find("[data-testid='sessions-open-schedules']").Click();

        pane.WaitForElement("[data-testid='schedules-empty']");
    }

    [Fact]
    public async Task The_page_reads_the_register_against_the_session_records()
    {
        // The weekly update's session is archived: the run reads Handled, and only the
        // held sweep still needs the person.
        using var context = Context(
            await RegisterAsync(),
            Session("running-1", AgentSessionState.Running, 1),
            Session("sun-run", AgentSessionState.Finished, 40, archived: true),
            Session("fri-run", AgentSessionState.Finished, 60));
        var pane = context.Render<SessionsPane>();

        pane.WaitForElement("[data-testid='sessions-row']");
        pane.Find("[data-testid='sessions-open-schedules']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Handled", pane.Find("[data-testid='schedules-row'][data-schedule='weekly-update'] [data-testid='schedules-row-chip']").TextContent.Trim());
            Assert.Equal("Held", pane.Find("[data-testid='schedules-row'][data-schedule='issue-sweep'] [data-testid='schedules-row-chip']").TextContent.Trim());
            Assert.Equal(["issue-sweep"], pane.FindAll("[data-testid='schedules-card']").Select(card => card.GetAttribute("data-schedule")));
        });
    }

    [Fact]
    public async Task The_breadcrumb_comes_back_to_the_list_with_its_filters_and_selection_as_they_were()
    {
        using var context = Context(await RegisterAsync(), Sample);
        var pane = context.Render<SessionsPane>();

        pane.WaitForElement("[data-testid='sessions-row']");
        pane.Find("[data-testid='sessions-view-all']").Click();
        pane.Find("[data-testid='sessions-row'][data-row-key='Claude/running-2']").Click();
        pane.WaitForAssertion(() =>
            Assert.Equal("Claude/running-2", pane.Find("[data-testid='sessions-detail']").GetAttribute("data-row-key")));

        pane.Find("[data-testid='sessions-open-schedules']").Click();

        pane.WaitForElement("[data-testid='schedules-page']");
        Assert.Empty(pane.FindAll("[data-testid='sessions-panel']"));

        pane.Find("[data-testid='schedules-back']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("true", pane.Find("[data-testid='sessions-view-all']").GetAttribute("aria-pressed"));
            Assert.Equal("Claude/running-2", pane.Find("[data-testid='sessions-detail']").GetAttribute("data-row-key"));
        });
    }

    [Fact]
    public async Task Back_puts_the_focus_on_the_Schedules_button_again()
    {
        using var context = Context(await RegisterAsync(), Sample);
        var pane = context.Render<SessionsPane>();

        pane.WaitForElement("[data-testid='sessions-row']");
        pane.Find("[data-testid='sessions-open-schedules']").Click();
        pane.WaitForElement("[data-testid='schedules-page']");

        Assert.Equal("schedules-page", context.JSInterop.Invocations["backlogFocus"][^1].Arguments[0]);

        pane.Find("[data-testid='schedules-back']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal("sessions-open-schedules", context.JSInterop.Invocations["backlogFocus"][^1].Arguments[0]));
    }

    [Fact]
    public async Task The_header_scope_narrows_the_page_and_its_badge_to_the_scoped_repositories()
    {
        var register = await RegisterAsync();
        await register.RecordAsync(
            new ScheduledRunReport("finance-sweep", "Finance sweep", "JSdotNet/finance", "0 * * * *", "fin-run", ScheduledRunEvent.Finished, NeedsYou: ["Check the import"]),
            Now.AddMinutes(-3),
            TestContext.Current.CancellationToken);
        using var context = Context(register, Sample);

        var pane = context.Render<SessionsPane>(parameters => parameters
            .Add(p => p.RepositoryScope, ["finance"])
            .Add(p => p.RepositoryAlias, repository => repository switch
            {
                "JSdotNet/finance" => "finance",
                "JSdotNet/Backlog" => "backlog",
                _ => null,
            }));

        pane.WaitForAssertion(() =>
            Assert.StartsWith("1", pane.Find("[data-testid='sessions-schedules-badge']").TextContent.Trim(), StringComparison.Ordinal));

        pane.Find("[data-testid='sessions-open-schedules']").Click();

        pane.WaitForAssertion(() =>
            Assert.Equal(["finance-sweep"], pane.FindAll("[data-testid='schedules-row']").Select(row => row.GetAttribute("data-schedule"))));
    }

    [Fact]
    public async Task Open_run_comes_back_to_the_list_on_the_runs_session_widening_the_filters_to_it()
    {
        using var context = Context(await RegisterAsync(), Sample);
        var pane = context.Render<SessionsPane>();

        // The list opens on Live, which a finished run's session is not in.
        pane.WaitForElement("[data-testid='sessions-row']");
        Assert.Equal("true", pane.Find("[data-testid='sessions-view-live']").GetAttribute("aria-pressed"));

        pane.Find("[data-testid='sessions-open-schedules']").Click();
        pane.WaitForElement("[data-testid='schedules-card']");

        var held = pane.Find("[data-testid='schedules-card'][data-schedule='issue-sweep']");
        held.QuerySelector("[data-testid='schedules-card-open']")!.Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='schedules-page']"));
            Assert.Equal("Claude/fri-run", pane.Find("[data-testid='sessions-detail']").GetAttribute("data-row-key"));
            Assert.Equal("true", pane.Find("[data-testid='sessions-row'][data-row-key='Claude/fri-run']").GetAttribute("data-focused"));
        });
    }

    [Fact]
    public async Task Open_run_on_a_session_this_PC_has_no_record_of_stays_on_the_page_and_says_so()
    {
        using var context = Context(
            await RegisterAsync(),
            Session("running-1", AgentSessionState.Running, 1));
        var pane = context.Render<SessionsPane>();

        pane.WaitForElement("[data-testid='sessions-row']");
        pane.Find("[data-testid='sessions-open-schedules']").Click();
        pane.WaitForElement("[data-testid='schedules-card']");

        pane.Find("[data-testid='schedules-card'][data-schedule='weekly-update'] [data-testid='schedules-card-open']").Click();

        pane.WaitForAssertion(() =>
            Assert.Contains("(sun-run)", pane.Find("[data-testid='schedules-open-missing']").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_register_that_cannot_be_read_says_so_on_the_page_and_leaves_the_list_alone()
    {
        var register = await RegisterAsync();
        register.Failure = new IOException("The database is locked.");
        using var context = Context(register, Sample);
        var pane = context.Render<SessionsPane>();

        pane.WaitForElement("[data-testid='sessions-row']");
        pane.Find("[data-testid='sessions-open-schedules']").Click();

        pane.WaitForAssertion(() =>
            Assert.Contains("The database is locked.", pane.Find("[data-testid='schedules-error']").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_schedule_alerts_Open_Schedules_link_opens_the_page_on_that_schedule()
    {
        using var context = Context(await RegisterAsync(), Sample);
        context.Services.AddSingleton<ISurfaceCatalog>(new NoSurfaces());
        var link = SurfaceLink.Parse("backlog://window/sessions?page=schedules&schedule=weekly-update")!;

        // The surface accepts the keys a schedule alert's link carries.
        Assert.Contains(SessionsSurfaceRegistration.PageKey, Registered().QueryKeys!);
        Assert.Contains(SessionsSurfaceRegistration.ScheduleKey, Registered().QueryKeys!);

        var surface = context.Render<SessionsSurface>(p => p.Add(c => c.Query, link.Query));

        // Weekly update is not the page's first schedule: the link picked it.
        surface.WaitForAssertion(() =>
        {
            Assert.NotNull(surface.Find("[data-testid='schedules-page']"));
            Assert.Equal("Weekly update", surface.Find("[data-testid='schedules-detail-title']").TextContent.Trim());
        });
    }

    [Fact]
    public async Task Back_from_a_page_the_link_opened_stays_on_the_list()
    {
        using var context = Context(await RegisterAsync(), Sample);
        var pane = context.Render<SessionsPane>(p => p.Add(c => c.OpenOnSchedules, true));

        pane.WaitForElement("[data-testid='schedules-page']");
        pane.Find("[data-testid='schedules-back']").Click();
        pane.Render();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='schedules-page']"));
            Assert.NotEmpty(pane.FindAll("[data-testid='sessions-panel']"));
        });
    }

    // --- The schedules requirements, case by case ------------------------------------------

    /// <summary>The pane with the Schedules page open, every row drawn.
    /// The header's button and the page are drawn before the pane's first read lands, so
    /// the page shows its empty state until the register's answer arrives off the pool;
    /// a check that finds a row at once then races that read. The page's content drops
    /// <c>aria-busy</c> once the read is in, which is the signal waited for.</summary>
    private static IRenderedComponent<SessionsPane> OpenSchedules(BunitContext context)
    {
        var pane = context.Render<SessionsPane>();
        pane.WaitForElement("[data-testid='sessions-open-schedules']").Click();
        pane.WaitForElement("[data-testid='schedules-page'] .schedules-page__content:not([aria-busy])");

        return pane;
    }

    private static string RowState(IRenderedComponent<SessionsPane> pane, string schedule) =>
        pane.Find($"[data-testid='schedules-row'][data-schedule='{schedule}'] [data-testid='schedules-row-chip']").TextContent.Trim();

    /// <summary>Waits for the row rather than finding it: the page draws before the register's
    /// read lands, so a row is not there yet on a loaded machine.</summary>
    private static void OpenDetail(IRenderedComponent<SessionsPane> pane, string schedule) =>
        pane.WaitForElement($"[data-testid='schedules-row'][data-schedule='{schedule}'] [data-testid='schedules-row-name']").Click();

    private static string RunChip(IRenderedComponent<SessionsPane> pane, string session) =>
        pane.Find($"[data-testid='schedules-detail-run'][data-session='{session}'] [data-testid='schedules-detail-run-chip']").TextContent.Trim();

    private static Task RecordAsync(InMemoryScheduleRegister register, string schedule, string session, ScheduledRunEvent @event, int minutesAgo, string? verdict = null, IReadOnlyList<string>? needsYou = null, string? heldBy = null) =>
        register.RecordAsync(
            new ScheduledRunReport(schedule, schedule == "issue-sweep" ? "Issue sweep" : "Weekly update", "JSdotNet/Backlog", "0 * * * *", session, @event, verdict, needsYou, heldBy),
            Now.AddMinutes(-minutesAgo));

    [Fact]
    public async Task A_schedule_s_first_run()
    {
        // Given a schedule Backlog has no report of
        var register = new InMemoryScheduleRegister();
        Assert.Empty(await register.ListAsync(TestContext.Current.CancellationToken));

        // When its first run reports its start with the schedule's id, title, repository and cron
        await register.RecordAsync(new ScheduledRunReport("weekly-update", "Weekly update", "JSdotNet/Backlog", "0 * * * *", "mon-run", ScheduledRunEvent.Started), Now.AddMinutes(-2), TestContext.Current.CancellationToken);
        using var context = Context(register, Session("mon-run", AgentSessionState.Running, 1));
        var pane = OpenSchedules(context);
        OpenDetail(pane, "weekly-update");

        // Then the schedule appears on the Schedules page with that run reading No summary yet
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["weekly-update"], pane.FindAll("[data-testid='schedules-row']").Select(row => row.GetAttribute("data-schedule")));
            Assert.Equal("No summary yet", RowState(pane, "weekly-update"));
            Assert.Equal("No summary yet", RunChip(pane, "mon-run"));
        });
    }

    [Fact]
    public void A_schedule_that_never_ran()
    {
        // Given a schedule in Claude Desktop that has not fired yet: no run has reported to Backlog.
        // The pane's ports — the schedule register and the session records — have no way to hold
        // a schedule's definition: the one file Claude Desktop keeps its schedules in,
        // scheduled-tasks.json beside the session records, is never read by the session reader
        // (ClaudeDesktopSessionReaderTests.Only_local_records_are_read_and_never_the_scheduled_tasks_file,
        // linked beside this test). So what this test can show is that the page lists nothing a
        // run did not report, while the session records do hold sessions.
        using var context = Context(new InMemoryScheduleRegister(), Sample);

        // When the person opens the Schedules page
        var pane = OpenSchedules(context);

        // Then the schedule is not listed
        pane.WaitForAssertion(() =>
        {
            Assert.NotNull(pane.Find("[data-testid='schedules-empty']"));
            Assert.Empty(pane.FindAll("[data-testid='schedules-row']"));
        });
    }

    [Fact]
    public async Task A_run_that_needs_the_person()
    {
        // Given a weekly update run that reported two Needs-you lines
        var register = new InMemoryScheduleRegister();
        await RecordAsync(register, "weekly-update", "sun-run", ScheduledRunEvent.Started, 10);
        await RecordAsync(register, "weekly-update", "sun-run", ScheduledRunEvent.Finished, 5, "needs-you", ["Review two pull requests", "Answer the release question"]);
        using var context = Context(register, Session("sun-run", AgentSessionState.Finished, 5));

        // When the person opens the Schedules page
        var pane = OpenSchedules(context);

        // Then the schedule reads Needs you and its card shows the two lines
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Needs you", RowState(pane, "weekly-update"));
            var card = pane.Find("[data-testid='schedules-card'][data-schedule='weekly-update']");
            Assert.Equal(
                ["Review two pull requests", "Answer the release question"],
                card.QuerySelectorAll("[data-testid='schedules-card-ask'] li").Select(line => line.TextContent.Trim()));
        });
    }

    [Fact]
    public async Task A_held_schedule()
    {
        // Given an issue sweep whose Friday run is not archived
        var register = new InMemoryScheduleRegister();
        await RecordAsync(register, "issue-sweep", "fri-run", ScheduledRunEvent.Started, 50);
        await RecordAsync(register, "issue-sweep", "fri-run", ScheduledRunEvent.Finished, 45, "needs-you", ["Answer the proposals"]);

        // When Monday's run reports that it skipped itself for that reason
        await RecordAsync(register, "issue-sweep", "mon-run", ScheduledRunEvent.Started, 4);
        await RecordAsync(register, "issue-sweep", "mon-run", ScheduledRunEvent.Skipped, 3, heldBy: "fri-run");
        using var context = Context(register, Session("fri-run", AgentSessionState.Finished, 45), Session("mon-run", AgentSessionState.Finished, 3));
        var pane = OpenSchedules(context);
        OpenDetail(pane, "issue-sweep");

        // Then the schedule reads Held
        pane.WaitForAssertion(() => Assert.Equal("Held", RowState(pane, "issue-sweep")));
        // And Monday's run is a Skipped line under it
        pane.WaitForAssertion(() => Assert.Equal("Skipped", RunChip(pane, "mon-run")));
    }

    [Fact]
    public async Task A_run_that_ends_on_an_error()
    {
        // Given a weekly update run whose turn ends on an API error
        var register = new InMemoryScheduleRegister();
        await RecordAsync(register, "weekly-update", "sun-run", ScheduledRunEvent.Started, 10);
        await RecordAsync(register, "weekly-update", "sun-run", ScheduledRunEvent.Failed, 5, "API Error: 529 overloaded");
        using var context = Context(register, Session("sun-run", AgentSessionState.Finished, 5));

        // When the person opens the Schedules page, and the schedule's detail where its runs are
        var pane = OpenSchedules(context);
        OpenDetail(pane, "weekly-update");

        // Then the schedule reads Failed and its latest run shows the error line
        pane.WaitForAssertion(() => Assert.Equal("Failed", RowState(pane, "weekly-update")));
        pane.WaitForAssertion(() =>
            Assert.Equal("Failed: API Error: 529 overloaded", pane.Find("[data-testid='schedules-detail-run'][data-session='sun-run'] [data-testid='schedules-detail-run-note']").TextContent.Trim()));
    }

    [Fact]
    public async Task The_person_archives_the_run()
    {
        // Given a schedule that reads Needs you
        var register = new InMemoryScheduleRegister();
        await RecordAsync(register, "weekly-update", "sun-run", ScheduledRunEvent.Started, 10);
        await RecordAsync(register, "weekly-update", "sun-run", ScheduledRunEvent.Finished, 5, "needs-you", ["Review two pull requests"]);
        var source = new StubSessionSource(Session("sun-run", AgentSessionState.Finished, 5));
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton<IAgentSessionSource>(source);
        context.Services.AddSingleton<IDeliveryRunSource>(new SessionsPaneTests.StubRunSource([], []));
        context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        context.Services.AddSingleton<IScheduleRegister>(register);
        var pane = OpenSchedules(context);
        OpenDetail(pane, "weekly-update");
        pane.WaitForAssertion(() => Assert.Equal("Needs you", RowState(pane, "weekly-update")));
        pane.WaitForAssertion(() => Assert.Equal("Needs you", RunChip(pane, "sun-run")));

        // When the person archives the run's session in Claude Desktop
        source.Sessions = [Session("sun-run", AgentSessionState.Finished, 5, archived: true)];
        pane.Find("[data-testid='schedules-refresh']").Click();

        // Then the run reads Handled at the next reading of the session records
        pane.WaitForAssertion(() => Assert.Equal("Handled", RunChip(pane, "sun-run")));
    }

    [Fact]
    public async Task A_later_run_recovers_the_schedule()
    {
        // Given a weekly update whose Tuesday run failed
        var register = new InMemoryScheduleRegister();
        await RecordAsync(register, "weekly-update", "tue-run", ScheduledRunEvent.Started, 50);
        await RecordAsync(register, "weekly-update", "tue-run", ScheduledRunEvent.Failed, 45, "gh: authentication required");

        // When its Wednesday run finishes Review ready
        await RecordAsync(register, "weekly-update", "wed-run", ScheduledRunEvent.Started, 10);
        await RecordAsync(register, "weekly-update", "wed-run", ScheduledRunEvent.Finished, 5, "review-ready");
        using var context = Context(register, Session("tue-run", AgentSessionState.Finished, 45), Session("wed-run", AgentSessionState.Finished, 5));
        var pane = OpenSchedules(context);
        OpenDetail(pane, "weekly-update");

        // Then the Tuesday run reads Handled
        pane.WaitForAssertion(() => Assert.Equal("Handled", RunChip(pane, "tue-run")));
        // And the schedule reads Review ready
        pane.WaitForAssertion(() => Assert.Equal("Review ready", RowState(pane, "weekly-update")));
    }

    [Fact]
    public async Task A_recovered_run_still_holds_the_next_one()
    {
        // Given an issue sweep whose failed Friday run a later run recovered, with the Friday session not archived
        var register = new InMemoryScheduleRegister();
        await RecordAsync(register, "issue-sweep", "fri-run", ScheduledRunEvent.Started, 50);
        await RecordAsync(register, "issue-sweep", "fri-run", ScheduledRunEvent.Failed, 45, "gh: authentication required");
        await RecordAsync(register, "issue-sweep", "sat-run", ScheduledRunEvent.Started, 30);
        await RecordAsync(register, "issue-sweep", "sat-run", ScheduledRunEvent.Finished, 25, "review-ready");

        // When Monday's run skips itself for the Friday run
        await RecordAsync(register, "issue-sweep", "mon-run", ScheduledRunEvent.Started, 4);
        await RecordAsync(register, "issue-sweep", "mon-run", ScheduledRunEvent.Skipped, 3, heldBy: "fri-run");
        using var context = Context(register, Session("fri-run", AgentSessionState.Finished, 45), Session("sat-run", AgentSessionState.Finished, 25), Session("mon-run", AgentSessionState.Finished, 3));
        var pane = OpenSchedules(context);

        // Then the schedule reads Held
        pane.WaitForAssertion(() => Assert.Equal("Held", RowState(pane, "issue-sweep")));
    }

    [Fact]
    public async Task The_machine_was_asleep()
    {
        // Given a schedule due at 05:30 whose runs have reported before
        var zone = TimeZoneInfo.Local;
        var at = new DateTime(2026, 11, 11, 6, 1, 0, DateTimeKind.Unspecified);
        var now = new DateTimeOffset(at, zone.GetUtcOffset(at));
        var register = new InMemoryScheduleRegister();
        await register.RecordAsync(new ScheduledRunReport("weekly-update", "Weekly update", "JSdotNet/Backlog", "30 5 * * *", "tue-run", ScheduledRunEvent.Started), now.AddDays(-1).AddMinutes(-31), TestContext.Current.CancellationToken);
        await register.RecordAsync(new ScheduledRunReport("weekly-update", null, null, null, "tue-run", ScheduledRunEvent.Finished, "review-ready"), now.AddDays(-1).AddMinutes(-20), TestContext.Current.CancellationToken);

        // When it is 06:01 and no run has reported its start since 05:30
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton<IAgentSessionSource>(new StubSessionSource(Session("tue-run", AgentSessionState.Finished, 60 * 24)));
        context.Services.AddSingleton<IDeliveryRunSource>(new SessionsPaneTests.StubRunSource([], []));
        context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(now));
        context.Services.AddSingleton<IScheduleRegister>(register);
        var pane = OpenSchedules(context);

        // Then the schedule reads Missed
        pane.WaitForAssertion(() => Assert.Equal("Missed", RowState(pane, "weekly-update")));
    }

    private static ShellSurface Registered()
    {
        var services = new ServiceCollection().AddSessionsSurface();
        return services.Select(descriptor => descriptor.ImplementationInstance).OfType<ShellSurface>().Single(surface => surface.Id == SessionsSurfaceRegistration.SurfaceId);
    }

    private sealed class NoSurfaces : ISurfaceCatalog
    {
        public IReadOnlyList<ShellSurface> Surfaces => [];

        public bool TryGet(string surfaceId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ShellSurface? surface)
        {
            surface = null;
            return false;
        }
    }
}
