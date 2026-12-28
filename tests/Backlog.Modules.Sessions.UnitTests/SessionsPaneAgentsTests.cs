using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.UI;
using Backlog.SharedKernel;
using Backlog.Tests;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// The loop sessions in the Sessions pane (local ADR 0094 §12–§14; the design's
/// "Sessions pane" and "Loop session states" artboards): the Agents section that leads
/// the list, the Agent purpose, a loop session's card with its capacity tiles, its work
/// list and its Pause, Resume and Stop, and the Scheduled fold's count of the schedules
/// that need the person with its way to the Schedules page.
/// </summary>
public sealed class SessionsPaneAgentsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 11, 12, 0, 0, TimeSpan.Zero);

    private const string DispatcherId = "dispatcher-1";
    private const string TenderId = "tender-1";
    private const string ManagerId = "project-manager-1";

    // --- The Agents section ----------------------------------------------------

    [Fact]
    public void The_agents_section_leads_the_list_with_one_row_per_loop_session()
    {
        using var context = new Harness(
            Session("task-1", "Fix the importer", lastActivity: Noon.AddMinutes(-1)),
            Session(DispatcherId, "📡 SESSION DISPATCHER", lastActivity: Noon.AddMinutes(-30)),
            Session(TenderId, "🧠 BRAIN TENDER", lastActivity: Noon.AddMinutes(-40)));

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var groups = pane.FindAll("[data-testid='sessions-group']");
            Assert.Equal(AgentSessionGroups.AgentsKey, groups[0].GetAttribute("data-group-key"));
            Assert.Equal("Agents", groups[0].QuerySelector("[data-testid='sessions-group-name']")!.TextContent.Trim());

            var titles = groups[0].QuerySelectorAll("[data-testid='sessions-title']").Select(title => title.TextContent.Trim()).ToList();
            Assert.Equal(["📡 SESSION DISPATCHER", "🧠 BRAIN TENDER"], titles);

            // The task session is not among them: it sits in the sections after.
            Assert.DoesNotContain(groups.Skip(1), group => group.QuerySelectorAll("[data-testid='sessions-title']").Any(title => title.TextContent.Contains("DISPATCHER", StringComparison.Ordinal)));
            Assert.Contains(groups.Skip(1), group => group.TextContent.Contains("Fix the importer", StringComparison.Ordinal));
        });
    }

    [Theory]
    [InlineData("repository")]
    [InlineData("purpose")]
    [InlineData("plan")]
    public async Task The_agents_section_leads_under_every_grouping(string grouping)
    {
        using var context = new Harness(
            Session("task-1", "Fix the importer", lastActivity: Noon.AddMinutes(-1)),
            Session(DispatcherId, "📡 SESSION DISPATCHER", lastActivity: Noon.AddMinutes(-30)));

        var pane = context.Render();
        pane.WaitForElement("[data-testid='sessions-row']");

        await pane.ChangeAsync("[data-testid='sessions-grouping-filter'] select", grouping);

        pane.WaitForAssertion(() =>
        {
            var groups = pane.FindAll("[data-testid='sessions-group']");
            Assert.Equal(AgentSessionGroups.AgentsKey, groups[0].GetAttribute("data-group-key"));
            Assert.Equal("Agents", groups[0].QuerySelector("[data-testid='sessions-group-name']")!.TextContent.Trim());
        });
    }

    [Fact]
    public void A_loop_row_wears_its_loop_state_and_a_line_of_what_it_holds()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, held: new LoopHeldWork(Requests: 1, Deliveries: 1, Sessions: 1, Notes: 0), at: Noon.AddSeconds(-40));
        context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-5)));
        context.Requests.Add(SessionRequests.ForPlan("loop-health", "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-4)));

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var row = pane.Find("[data-testid='sessions-row']");
            Assert.Equal("Agent", row.QuerySelector("[data-testid='sessions-purpose']")!.TextContent.Trim());
            Assert.Equal("Listening", row.QuerySelector("[data-testid='sessions-loop-row-state']")!.TextContent.Trim());
            Assert.Equal("2 requests waiting · 1 of 3 sessions working · 1 answer to deliver", row.QuerySelector("[data-testid='sessions-loop-holds']")!.TextContent.Trim());
            Assert.Equal("checked in 40 s ago", row.QuerySelector("[data-testid='sessions-loop-row-check-in']")!.TextContent.Trim());

            // The process's own chip gives way to the loop's.
            Assert.Null(row.QuerySelector(".badge--integration-running"));
        });
    }

    /// <summary>A paused queue hands its requests to no dispatcher, so the Listening row says
    /// the queue is paused and how many it holds, not that they wait.</summary>
    [Fact]
    public async Task A_dispatchers_row_over_a_paused_queue_says_the_queue_is_paused()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, held: new LoopHeldWork(Requests: 0, Deliveries: 1, Sessions: 1, Notes: 0), at: Noon.AddSeconds(-40));
        context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-5)));
        await context.Requests.SetPausedAsync(true, TestContext.Current.CancellationToken);

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var row = pane.Find("[data-testid='sessions-row']");
            Assert.Equal("Listening", row.QuerySelector("[data-testid='sessions-loop-row-state']")!.TextContent.Trim());
            Assert.Equal("Queue paused · 1 request · 1 of 3 sessions working · 1 answer to deliver", row.QuerySelector("[data-testid='sessions-loop-holds']")!.TextContent.Trim());
        });
    }

    [Fact]
    public void A_loop_that_never_checked_in_says_so_on_its_row_and_in_its_card()
    {
        using var context = new Harness(Session(TenderId, "🧠 BRAIN TENDER"));

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(LoopSessionView.NoCheckIn, pane.Find("[data-testid='sessions-loop-row-state']").TextContent.Trim());
            Assert.Empty(pane.FindAll("[data-testid='sessions-loop-holds']"));
            Assert.Equal("/loop /backlog-tools:tend-brain", pane.Find("[data-testid='sessions-loop-command']").TextContent.Trim());
            Assert.NotNull(pane.Find("[data-testid='sessions-loop-command-copy']"));
            Assert.NotNull(pane.Find("[data-testid='sessions-loop-no-check-in']"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-loop-pause']"));
        });
    }

    [Theory]
    [InlineData(-1, AgentSessionState.Running, false, "Listening", "live")]
    [InlineData(-45, AgentSessionState.Running, false, "Stalled", "alert")]
    [InlineData(-1, AgentSessionState.Finished, false, "Not running", "fault")]
    [InlineData(-1, AgentSessionState.Running, true, "Not running", "fault")]
    public void A_loop_rows_chip_follows_its_loop_state(int checkedInMinutesAgo, AgentSessionState process, bool archived, string label, string tone)
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER", state: process, archived: archived));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, heartbeatMinutes: 30, at: Noon.AddMinutes(checkedInMinutesAgo));

        var pane = context.Render(view: "all");

        pane.WaitForAssertion(() =>
        {
            var chip = pane.Find("[data-testid='sessions-loop-row-state']");
            Assert.Equal(label, chip.TextContent.Trim());
            Assert.Contains($"badge--tone-{tone}", chip.ClassName, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void A_dispatcher_holding_reads_Holding_and_the_brain_tender_never_does()
    {
        using var context = new Harness(
            Session(DispatcherId, "📡 SESSION DISPATCHER", lastActivity: Noon.AddMinutes(-1)),
            Session(TenderId, "🧠 BRAIN TENDER", lastActivity: Noon.AddMinutes(-2)));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Holding);
        context.CheckIn(TenderId, LoopKind.BrainTender, activity: LoopActivity.Holding, held: new LoopHeldWork(0, 0, 0, 3));

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var chips = pane.FindAll("[data-testid='sessions-loop-row-state']").Select(chip => chip.TextContent.Trim()).ToList();
            Assert.Equal(["Holding", "Listening"], chips);
            Assert.Equal("3 notes in hand", pane.FindAll("[data-testid='sessions-loop-holds']")[1].TextContent.Trim());
        });
    }

    // --- The loop's own limits and the app's reading (local ADR 0094 §13) ---------------

    [Fact]
    public void A_loop_rows_held_line_counts_against_the_limit_the_loop_sent()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, held: new LoopHeldWork(0, 0, 1, 0), limits: new CapacityLimits(2, 80, 80, 4));
        context.Capacity = new CapacityReading(1, 10, 10, 20, CapacityLimits.Default);

        var pane = context.Render();

        pane.WaitForAssertion(() =>
            Assert.Equal("0 requests waiting · 1 of 2 sessions working · 0 answers to deliver", pane.Find("[data-testid='sessions-loop-holds']").TextContent.Trim()));
    }

    [Fact]
    public void The_pane_measures_plan_usage_for_the_dispatcher_that_checked_in_last()
    {
        const string OtherId = "0c1e1f6e-2d0b-4b52-9a57-6a4f0c1d7e21";
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"), Session(OtherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(OtherId, LoopKind.Dispatcher, at: Noon.AddMinutes(-9), accountFolder: "D:/claude/old");
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, at: Noon.AddMinutes(-1), accountFolder: "D:/claude/work");

        var pane = context.Render();

        pane.WaitForAssertion(() => Assert.Equal(new PlanUsageAccount("D:/claude/work", DispatcherId), context.MeasuredFor));
    }

    /// <summary>The scenario "Plan usage holds the queue", on the row: Holding from the
    /// app's reading at the check-in, whatever the loop said, and the limit named.</summary>
    [Fact]
    public void A_holding_dispatchers_row_names_the_limit_that_holds_it()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(
            DispatcherId,
            LoopKind.Dispatcher,
            activity: LoopActivity.Listening,
            reading: new CapacityReading(1, 84, 30, 12, CapacityLimits.Default),
            workWaiting: 2);

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var row = pane.Find("[data-testid='sessions-row']");
            Assert.Equal("Holding", row.QuerySelector("[data-testid='sessions-loop-row-state']")!.TextContent.Trim());
            Assert.Equal("Plan usage is 84%, over the 80% limit.", row.QuerySelector("[data-testid='sessions-loop-row-holding']")!.TextContent.Trim());
        });
    }

    /// <summary>A session ended after the check-in that read 3 of 3: while the row reads
    /// Holding from that reading, its held line counts the same sessions as its Holding line.</summary>
    [Fact]
    public void A_holding_rows_held_line_and_holding_line_count_the_same_sessions()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, reading: new CapacityReading(3, 40, 30, 12, CapacityLimits.Default), workWaiting: 2);
        context.Capacity = new CapacityReading(2, 40, 30, 12, CapacityLimits.Default);

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var row = pane.Find("[data-testid='sessions-row']");
            Assert.Equal("Holding", row.QuerySelector("[data-testid='sessions-loop-row-state']")!.TextContent.Trim());
            Assert.Equal("0 requests waiting · 3 of 3 sessions working · 0 answers to deliver", row.QuerySelector("[data-testid='sessions-loop-holds']")!.TextContent.Trim());
            Assert.Equal("3 of 3 sessions are working, the limit.", row.QuerySelector("[data-testid='sessions-loop-row-holding']")!.TextContent.Trim());
        });
    }

    [Fact]
    public void A_listening_dispatchers_row_names_no_limit()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, reading: new CapacityReading(1, 40, 30, 12, CapacityLimits.Default), workWaiting: 2);

        var pane = context.Render();

        pane.WaitForAssertion(() => Assert.Equal("Listening", pane.Find("[data-testid='sessions-loop-row-state']").TextContent.Trim()));
        Assert.Empty(pane.FindAll("[data-testid='sessions-loop-row-holding']"));
    }

    [Fact]
    public void A_dispatchers_tiles_hold_the_figures_against_the_limits_the_loop_sent()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, limits: new CapacityLimits(2, 70, 90, 8));
        context.Capacity = new CapacityReading(1, 75, 34, 11.6, CapacityLimits.Default);

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var tiles = pane.Find("[data-testid='sessions-loop-capacity']");
            Assert.Equal(("Sessions", "1 / 2", "working now"), Tile(tiles, "loop-capacity-sessions"));
            Assert.Equal(("Plan usage", "75%", "limit 70% · reached"), Tile(tiles, "loop-capacity-usage"));
            Assert.Equal(("CPU", "34%", "limit 90%"), Tile(tiles, "loop-capacity-cpu"));
            Assert.Equal(("Free memory", "11 GB", "needs 8 GB"), Tile(tiles, "loop-capacity-memory"));
        });
    }

    // --- The Purpose filter ----------------------------------------------------

    [Fact]
    public async Task The_purpose_filter_offers_Agent_with_its_tally_and_narrows_to_the_loops()
    {
        using var context = new Harness(
            Session("task-1", "Fix the importer", lastActivity: Noon.AddMinutes(-1)),
            Session(DispatcherId, "📡 SESSION DISPATCHER", lastActivity: Noon.AddMinutes(-30)),
            Session(TenderId, "🧠 BRAIN TENDER", lastActivity: Noon.AddMinutes(-40)));

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var agent = pane.Find("[data-testid='sessions-purpose-agent']");
            Assert.StartsWith("Agent", agent.TextContent.Trim(), StringComparison.Ordinal);
            Assert.Equal("2", agent.QuerySelector("[data-testid='sessions-purpose-tally']")!.TextContent.Trim());

            // Offered first, after All, as the section leads the list.
            var options = pane.FindAll("[data-testid='sessions-purpose-filter'] button").Select(button => button.GetAttribute("data-testid")).ToList();
            Assert.Equal(["sessions-purpose-all", "sessions-purpose-agent"], options.Take(2));
        });

        await pane.ClickAsync("[data-testid='sessions-purpose-agent']");

        pane.WaitForAssertion(() =>
            Assert.Equal(
                ["📡 SESSION DISPATCHER", "🧠 BRAIN TENDER"],
                pane.FindAll("[data-testid='sessions-title']").Select(title => title.TextContent.Trim())));
    }

    // --- The loop card -----------------------------------------------------------

    [Fact]
    public void A_dispatchers_card_shows_its_command_last_check_in_and_wake_reasons()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, heartbeatMinutes: 30, at: Noon.AddSeconds(-40));

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var card = pane.Find("[data-testid='sessions-detail'] [data-testid='sessions-loop']");
            Assert.Equal("/loop /backlog-desktop:dispatch-sessions", card.QuerySelector("[data-testid='sessions-loop-command']")!.TextContent.Trim());
            Assert.Equal("Listening", card.QuerySelector("[data-testid='sessions-loop-state']")!.TextContent.Trim());
            Assert.StartsWith("Last check-in 40 s ago · every 30 minutes", card.QuerySelector("[data-testid='sessions-loop-check-in']")!.TextContent.Trim(), StringComparison.Ordinal);
            Assert.Equal(
                "Wakes on a new request, a freed slot, an answer to deliver, or the 30-minute heartbeat.",
                card.QuerySelector("[data-testid='sessions-loop-wakes']")!.TextContent.Trim());

            // A loop runs no delivery flow and produces no pull request.
            Assert.Empty(pane.FindAll("[data-testid='sessions-no-run']"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-pull-request-card']"));
            Assert.Equal("Listening", pane.Find("[data-testid='sessions-detail-loop-state']").TextContent.Trim());
        });
    }

    [Fact]
    public void A_dispatchers_card_shows_the_four_capacity_tiles_and_marks_the_limit_reached()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);
        context.Capacity = new CapacityReading(1, 84, 34, 11.6, CapacityLimits.Default);

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var tiles = pane.Find("[data-testid='sessions-loop-capacity']");
            Assert.Equal(("Sessions", "1 / 3", "working now"), Tile(tiles, "loop-capacity-sessions"));
            Assert.Equal(("Plan usage", "84%", "limit 80% · reached"), Tile(tiles, "loop-capacity-usage"));
            Assert.Equal(("CPU", "34%", "limit 80%"), Tile(tiles, "loop-capacity-cpu"));
            Assert.Equal(("Free memory", "11 GB", "needs 4 GB"), Tile(tiles, "loop-capacity-memory"));

            Assert.Equal("true", tiles.QuerySelector("[data-testid='loop-capacity-usage']")!.GetAttribute("data-held"));
            Assert.Equal("false", tiles.QuerySelector("[data-testid='loop-capacity-cpu']")!.GetAttribute("data-held"));
        });
    }

    [Fact]
    public void A_capacity_figure_the_machine_cannot_give_reads_unavailable()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);
        context.Capacity = new CapacityReading(0, null, null, null, CapacityLimits.Default);

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(4, pane.FindAll("[data-testid='sessions-loop-capacity'] .metric-tile").Count);
            Assert.Contains("Not measured on this machine", pane.Find("[data-testid='loop-capacity-cpu']").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void The_brain_tenders_card_has_no_capacity_and_no_work_list()
    {
        using var context = new Harness(Session(TenderId, "🧠 BRAIN TENDER"));
        context.CheckIn(TenderId, LoopKind.BrainTender, heartbeatMinutes: 60);
        context.Capacity = new CapacityReading(1, 10, 10, 20, CapacityLimits.Default);

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("/loop /backlog-tools:tend-brain", pane.Find("[data-testid='sessions-loop-command']").TextContent.Trim());
            Assert.Equal("Wakes on the 1-hour heartbeat to file the inbox.", pane.Find("[data-testid='sessions-loop-wakes']").TextContent.Trim());
            Assert.Empty(pane.FindAll("[data-testid='sessions-loop-capacity']"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-loop-work']"));
        });
    }

    /// <summary>A project manager that checked in reads Listening on its row and card, with the
    /// repository it answers for, its own /loop line, no capacity and no work list (local ADR
    /// 0094 §16).</summary>
    [Fact]
    public void A_checked_in_project_manager_shows_its_repository_where_the_dispatchers_heartbeat_shows()
    {
        using var context = new Harness(Session(ManagerId, "📋 PROJECT MANAGER"));
        context.CheckIn(ManagerId, LoopKind.ProjectManager, heartbeatMinutes: 10, at: Noon.AddSeconds(-40), repository: "JSdotNet/Backlog");
        context.Capacity = new CapacityReading(1, 10, 10, 20, CapacityLimits.Default);

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var row = pane.Find("[data-testid='sessions-row']");
            Assert.Equal("Agent", row.QuerySelector("[data-testid='sessions-purpose']")!.TextContent.Trim());
            Assert.Equal("Listening", row.QuerySelector("[data-testid='sessions-loop-row-state']")!.TextContent.Trim());
            Assert.Equal("Project manager of JSdotNet/Backlog", row.QuerySelector("[data-testid='sessions-loop-holds']")!.TextContent.Trim());
            Assert.Equal("checked in 40 s ago", row.QuerySelector("[data-testid='sessions-loop-row-check-in']")!.TextContent.Trim());

            var card = pane.Find("[data-testid='sessions-detail'] [data-testid='sessions-loop']");
            Assert.Equal("/loop /backlog-herdr:project-manager JSdotNet/Backlog", card.QuerySelector("[data-testid='sessions-loop-command']")!.TextContent.Trim());
            Assert.Equal("Project manager of JSdotNet/Backlog", card.QuerySelector("[data-testid='sessions-loop-repository']")!.TextContent.Trim());
            Assert.StartsWith("Last check-in 40 s ago · every 10 minutes", card.QuerySelector("[data-testid='sessions-loop-check-in']")!.TextContent.Trim(), StringComparison.Ordinal);
            Assert.Equal(
                "Wakes on the 10-minute heartbeat to answer, watch and steer its repository's sessions.",
                card.QuerySelector("[data-testid='sessions-loop-wakes']")!.TextContent.Trim());
            Assert.Empty(pane.FindAll("[data-testid='sessions-loop-capacity']"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-loop-work']"));
        });
    }

    /// <summary>A project manager's card lists what it answered and decided today, its own
    /// repository's alone, each delegated decision saying it rests on the person's queue approval
    /// (local ADR 0094 §17); a day with none says so.</summary>
    [Fact]
    public async Task A_project_managers_card_lists_what_its_tick_did_today_for_its_repository()
    {
        using var context = new Harness(Session(ManagerId, "📋 PROJECT MANAGER"));
        context.CheckIn(ManagerId, LoopKind.ProjectManager, heartbeatMinutes: 10, at: Noon.AddSeconds(-40), repository: "JSdotNet/Backlog");
        var digest = new ListedDigest();
        await digest.AppendAsync(new ProjectManagerDigestEntry(Guid.NewGuid(), "JSdotNet/Backlog", ProjectManagerDigestKind.Answer, Noon.AddMinutes(-30), "Which database?", "Postgres", null), TestContext.Current.CancellationToken);
        await digest.AppendAsync(new ProjectManagerDigestEntry(Guid.NewGuid(), "JSdotNet/Backlog", ProjectManagerDigestKind.GateDecision, Noon.AddMinutes(-10), "personal-validation of run run-1", "approve, under your queue approval", "Criteria hold."), TestContext.Current.CancellationToken);
        await digest.AppendAsync(new ProjectManagerDigestEntry(Guid.NewGuid(), "JSdotNet/Fincent", ProjectManagerDigestKind.Answer, Noon.AddMinutes(-5), "Elsewhere?", "Yes", null), TestContext.Current.CancellationToken);
        await digest.AppendAsync(new ProjectManagerDigestEntry(Guid.NewGuid(), "JSdotNet/Backlog", ProjectManagerDigestKind.Verdict, Noon.AddMinutes(-4), "#12@abc1234", "ready", null, PullRequest: 12, Head: "abc1234", MergeOrder: [12, 9]), TestContext.Current.CancellationToken);
        await digest.AppendAsync(new ProjectManagerDigestEntry(Guid.NewGuid(), "JSdotNet/Backlog", ProjectManagerDigestKind.GatePassed, Noon.AddMinutes(-3), "run-2:pv", "checks red", null), TestContext.Current.CancellationToken);
        context.Digest = digest;

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var entries = pane.FindAll("[data-testid='sessions-loop-digest-entry']");
            Assert.Equal(4, entries.Count);
            Assert.Equal("answer", entries[0].GetAttribute("data-kind"));
            Assert.Equal("11:30 Answered Which database?: Postgres", entries[0].TextContent.Trim());
            Assert.Equal("gate-decision", entries[1].GetAttribute("data-kind"));
            Assert.Contains("under your queue approval", entries[1].TextContent, StringComparison.Ordinal);
            Assert.Equal("verdict", entries[2].GetAttribute("data-kind"));
            Assert.Equal("11:56 Verdict on #12 at abc1234: ready; merge order #12, #9", entries[2].TextContent.Trim());
            Assert.Equal("gate-to-person", entries[3].GetAttribute("data-kind"));
        });
    }

    [Fact]
    public void A_project_manager_with_nothing_answered_today_says_so()
    {
        using var context = new Harness(Session(ManagerId, "📋 PROJECT MANAGER"));
        context.CheckIn(ManagerId, LoopKind.ProjectManager, heartbeatMinutes: 10, at: Noon.AddSeconds(-40), repository: "JSdotNet/Backlog");
        context.Digest = new ListedDigest();

        var pane = context.Render();

        pane.WaitForAssertion(() =>
            Assert.Equal("Nothing answered, decided, steered or reviewed today.", pane.Find("[data-testid='sessions-loop-digest-empty']").TextContent.Trim()));
    }

    /// <summary>The digest is kept per day (local ADR 0094 §17): the card steps back to any earlier
    /// day, says one with nothing in it, and never steps past today.</summary>
    [Fact]
    public async Task A_project_managers_card_steps_back_to_an_earlier_days_digest_and_forward_to_today()
    {
        using var context = new Harness(Session(ManagerId, "📋 PROJECT MANAGER"));
        context.CheckIn(ManagerId, LoopKind.ProjectManager, heartbeatMinutes: 10, at: Noon.AddSeconds(-40), repository: "JSdotNet/Backlog");
        var digest = new ListedDigest();
        await digest.AppendAsync(new ProjectManagerDigestEntry(Guid.NewGuid(), "JSdotNet/Backlog", ProjectManagerDigestKind.Answer, Noon.AddMinutes(-30), "Today's question?", "Yes", null), TestContext.Current.CancellationToken);
        await digest.AppendAsync(new ProjectManagerDigestEntry(Guid.NewGuid(), "JSdotNet/Backlog", ProjectManagerDigestKind.Answer, Noon.AddDays(-2), "An earlier question?", "No", null), TestContext.Current.CancellationToken);
        context.Digest = digest;
        var today = ProjectManagers.DayOf(Noon, TimeZoneInfo.Utc);
        string Name(int daysAgo) => today.AddDays(-daysAgo).ToString("ddd d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

        var pane = context.Render();

        pane.WaitForAssertion(() => Assert.Contains("Today's question?", pane.Find("[data-testid='sessions-loop-digest']").TextContent, StringComparison.Ordinal));
        Assert.Contains("Today", pane.Find("[data-testid='sessions-loop-digest-day']").TextContent, StringComparison.Ordinal);
        Assert.True(pane.Find("[data-testid='sessions-loop-digest-next']").HasAttribute("disabled"));

        await StepDigestAsync(pane, "previous");
        pane.WaitForAssertion(() => Assert.Equal(
            $"Nothing answered, decided, steered or reviewed on {Name(1)}.",
            pane.Find("[data-testid='sessions-loop-digest-empty']").TextContent.Trim()));

        await StepDigestAsync(pane, "previous");
        pane.WaitForAssertion(() =>
        {
            Assert.Contains(Name(2), pane.Find("[data-testid='sessions-loop-digest-day']").TextContent, StringComparison.Ordinal);
            Assert.Contains("An earlier question?", Assert.Single(pane.FindAll("[data-testid='sessions-loop-digest-entry']")).TextContent, StringComparison.Ordinal);
        });

        // The pane's own re-read keeps the day the person moved to.
        var reads = digest.Reads;
        context.Advance(SessionsPane.LoopRefreshInterval);
        pane.WaitForAssertion(() => Assert.True(digest.Reads > reads));
        pane.WaitForAssertion(() => Assert.Contains("An earlier question?", pane.Find("[data-testid='sessions-loop-digest']").TextContent, StringComparison.Ordinal));

        await StepDigestAsync(pane, "next");
        await StepDigestAsync(pane, "next");
        pane.WaitForAssertion(() =>
        {
            Assert.Contains("Today's question?", pane.Find("[data-testid='sessions-loop-digest']").TextContent, StringComparison.Ordinal);
            Assert.True(pane.Find("[data-testid='sessions-loop-digest-next']").HasAttribute("disabled"));
        });
    }

    /// <summary>While an earlier day is still being read, the card keeps the day it shows: a
    /// day's name never stands above another day's entries.</summary>
    [Fact]
    public async Task A_day_still_being_read_leaves_the_digest_shown_and_its_day_as_they_were()
    {
        using var context = new Harness(Session(ManagerId, "📋 PROJECT MANAGER"));
        context.CheckIn(ManagerId, LoopKind.ProjectManager, heartbeatMinutes: 10, at: Noon.AddSeconds(-40), repository: "JSdotNet/Backlog");
        var digest = new ListedDigest();
        await digest.AppendAsync(new ProjectManagerDigestEntry(Guid.NewGuid(), "JSdotNet/Backlog", ProjectManagerDigestKind.Answer, Noon.AddMinutes(-30), "Today's question?", "Yes", null), TestContext.Current.CancellationToken);
        context.Digest = digest;

        var pane = context.Render();
        pane.WaitForAssertion(() => Assert.Contains("Today's question?", pane.Find("[data-testid='sessions-loop-digest']").TextContent, StringComparison.Ordinal));

        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        digest.Held = held.Task;
        var step = StepDigestAsync(pane, "previous");
        pane.Render();

        Assert.Contains("Today", pane.Find("[data-testid='sessions-loop-digest-day']").TextContent, StringComparison.Ordinal);
        Assert.Contains("Today's question?", pane.Find("[data-testid='sessions-loop-digest']").TextContent, StringComparison.Ordinal);

        held.SetResult();
        await step;
        pane.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Today", pane.Find("[data-testid='sessions-loop-digest-day']").TextContent, StringComparison.Ordinal);
            Assert.Empty(pane.FindAll("[data-testid='sessions-loop-digest-entry']"));
        });
    }

    /// <summary>Each project manager's card keeps its own day.</summary>
    [Fact]
    public async Task A_step_on_one_project_managers_card_leaves_anothers_on_its_own_day()
    {
        const string OtherId = "project-manager-2";
        using var context = new Harness(Session(ManagerId, "📋 PROJECT MANAGER"), Session(OtherId, "📋 PROJECT MANAGER"));
        context.CheckIn(ManagerId, LoopKind.ProjectManager, heartbeatMinutes: 10, at: Noon.AddSeconds(-40), repository: "JSdotNet/Backlog");
        context.CheckIn(OtherId, LoopKind.ProjectManager, heartbeatMinutes: 10, at: Noon.AddSeconds(-40), repository: "JSdotNet/devbook");
        context.Digest = new ListedDigest();
        var pane = context.Render();
        pane.WaitForElement("[data-testid='sessions-loop-digest-day']");
        string Day() => pane.Find("[data-testid='sessions-loop-digest-day']").TextContent;
        string Card() => pane.Find("[data-testid='sessions-loop']").TextContent;
        Task SelectAsync(int row) => pane.InvokeAsync(() => pane.FindAll("[data-testid='sessions-row']")[row].ClickAsync(new()));

        await SelectAsync(0);
        var first = Card();
        await StepDigestAsync(pane, "previous");
        pane.WaitForAssertion(() => Assert.DoesNotContain("Today", Day(), StringComparison.Ordinal));
        var stepped = Day();

        await SelectAsync(1);
        pane.WaitForAssertion(() => Assert.Contains("Today", Day(), StringComparison.Ordinal));
        Assert.NotEqual(first, Card());
        await StepDigestAsync(pane, "previous");
        await StepDigestAsync(pane, "previous");
        pane.WaitForAssertion(() => Assert.NotEqual(stepped, Day()));

        await SelectAsync(0);
        pane.WaitForAssertion(() => Assert.Equal(stepped, Day()));
    }

    /// <summary>A day that cannot be read says so, and the stepper stays, so the person can leave it.</summary>
    [Fact]
    public async Task A_day_that_cannot_be_read_says_so_and_keeps_the_stepper()
    {
        using var context = new Harness(Session(ManagerId, "📋 PROJECT MANAGER"));
        context.CheckIn(ManagerId, LoopKind.ProjectManager, heartbeatMinutes: 10, at: Noon.AddSeconds(-40), repository: "JSdotNet/Backlog");
        var digest = new ListedDigest();
        context.Digest = digest;
        var pane = context.Render();
        pane.WaitForElement("[data-testid='sessions-loop-digest-empty']");

        digest.Held = Task.FromException(new IOException("The database is locked."));
        await StepDigestAsync(pane, "previous");
        pane.WaitForElement("[data-testid='sessions-loop-digest-unavailable']");

        digest.Held = Task.CompletedTask;
        await StepDigestAsync(pane, "next");
        pane.WaitForElement("[data-testid='sessions-loop-digest-empty']");
    }

    /// <summary>Clicks the digest's <c>previous</c> or <c>next</c> day button, through
    /// <see cref="RaceSafeTestHelpers"/>: the task ends once the step is handled and drawn.</summary>
    private static Task StepDigestAsync(IRenderedComponent<SessionsPane> pane, string direction) =>
        pane.ClickAsync($"[data-testid='sessions-loop-digest-{direction}']");

    /// <summary>A digest held in memory, read by instant and repository; a read waits on <see cref="Held"/>.</summary>
    private sealed class ListedDigest : IProjectManagerDigest
    {
        private readonly List<ProjectManagerDigestEntry> _entries = [];
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public Task Held { get; set; } = Task.CompletedTask;

        public Task AppendAsync(ProjectManagerDigestEntry entry, CancellationToken cancellationToken = default)
        {
            _entries.Add(entry);
            return Task.CompletedTask;
        }

        public async Task<IReadOnlyList<ProjectManagerDigestEntry>> ListAsync(string? repository, DateTimeOffset from, DateTimeOffset until, CancellationToken cancellationToken = default)
        {
            await Held;
            Interlocked.Increment(ref _reads);

            return
            [
                .. _entries.Where(entry => entry.At >= from && entry.At < until
                    && (repository is null || string.Equals(entry.Repository, repository, StringComparison.OrdinalIgnoreCase))),
            ];
        }
    }

    /// <summary>A project manager quiet past its heartbeat plus ten minutes, its session still
    /// running, reads Stalled; it never reads Holding, since it starts nothing.</summary>
    [Fact]
    public void A_stalled_project_manager_reads_Stalled_and_never_Holding()
    {
        using var context = new Harness(Session(ManagerId, "📋 PROJECT MANAGER"));
        context.CheckIn(ManagerId, LoopKind.ProjectManager, LoopActivity.Holding, heartbeatMinutes: 10, at: Noon.AddMinutes(-21), repository: "JSdotNet/Backlog");

        var pane = context.Render(view: "all");

        pane.WaitForAssertion(() =>
        {
            var chip = pane.Find("[data-testid='sessions-loop-row-state']");
            Assert.Equal("Stalled", chip.TextContent.Trim());
            Assert.Contains("badge--tone-alert", chip.ClassName, StringComparison.Ordinal);
            Assert.Contains("quiet past", pane.Find("[data-testid='sessions-loop-check-in']").TextContent, StringComparison.Ordinal);
            Assert.Empty(pane.FindAll("[data-testid='sessions-loop-row-holding']"));
        });

        Assert.Equal(LoopState.Listening, LoopSessions.StateAt(
            LoopSessions.CheckIn(ManagerId, LoopKind.ProjectManager, LoopActivity.Holding, 10, LoopHeldWork.None, Noon) with { Repository = "JSdotNet/Backlog" },
            LoopProcess.Alive,
            Noon.AddMinutes(1)));
    }

    [Fact]
    public void A_dispatchers_card_lists_the_requests_and_deliveries_it_works_through()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);
        var entry = Guid.Parse("0b6c3f2e-1111-4222-8333-944445555666");
        context.Requests.Add(SessionRequests.ForEntry(entry, "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-10)));
        context.Requests.Add(SessionRequests.ForPlan("loop-health", "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-5)));
        var linked = SessionRequests.ForPlan("done-plan", "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-20)) with { State = SessionRequestState.Linked };
        context.Requests.Add(linked);
        context.Requests.Add(SessionRequests.ForShip(entry, new ShipRequestTarget("fix-pr-checks", 2280, "0a1b2c3d4e5f"), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-3)));
        context.Questions.AddPendingDelivery("waiting-1", "Which landing branch?", "main", Noon.AddMinutes(-2));

        var pane = context.Render();

        pane.WaitForAssertion(() =>
        {
            var items = pane.FindAll("[data-testid='sessions-loop-item']");
            Assert.Equal(["entry", "plan", "ship", "delivery"], items.Select(item => item.GetAttribute("data-kind")));
            Assert.Equal("Entry 0b6c3f2e", items[0].QuerySelector(".sessions-loop__what")!.TextContent.Trim());
            Assert.Equal("Requested", items[0].QuerySelector(".sessions-loop__item-state")!.TextContent.Trim());
            Assert.Equal("+loop-health", items[1].QuerySelector(".sessions-loop__what")!.TextContent.Trim());
            Assert.Equal("fix-pr-checks #2280", items[2].QuerySelector(".sessions-loop__what")!.TextContent.Trim());
            Assert.Equal("Which landing branch?", items[3].QuerySelector(".sessions-loop__what")!.TextContent.Trim());
            Assert.Equal("To deliver", items[3].QuerySelector(".sessions-loop__item-state")!.TextContent.Trim());

            // The kind is a glyph with no word in view; the word stays for a screen reader
            // and in the tooltip (.devbook/design/accessibility.md#iconography-accessibility).
            Assert.Equal(
                [
                    ("circle-dot-icon", "entry", "Entry request"),
                    ("list-todo-icon", "plan", "Plan request"),
                    ("git-pull-request-icon", "ship", "Ship request"),
                    ("user-check-icon", "delivery", "Answer to deliver"),
                ],
                items.Select(item => item.QuerySelector(".sessions-loop__kind")!)
                    .Select(kind => (
                        kind.QuerySelector("svg[aria-hidden='true']")!.ClassList.Single(),
                        kind.QuerySelector(".sr-only")!.TextContent.Trim(),
                        kind.GetAttribute("title"))));

            foreach (var kind in items.Select(item => item.QuerySelector(".sessions-loop__kind")!))
            {
                Assert.Single(kind.QuerySelectorAll("svg"));
                Assert.Equal(kind.QuerySelector(".sr-only")!.TextContent.Trim(), kind.TextContent.Trim());
            }
        });
    }

    /// <summary>The card lists the queue in the order the person ranked it, which the
    /// dispatcher takes it in (local ADR 0094 §4), not by age.</summary>
    [Fact]
    public void A_dispatchers_card_lists_a_reordered_queue_in_its_new_order()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);
        context.Requests.Add(SessionRequests.ForPlan("older", "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-10)) with { Rank = 1 });
        context.Requests.Add(SessionRequests.ForPlan("newer", "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-5)) with { Rank = 0 });

        var pane = context.Render();

        pane.WaitForAssertion(() =>
            Assert.Equal(
                ["+newer", "+older"],
                pane.FindAll("[data-testid='sessions-loop-item'] .sessions-loop__what").Select(what => what.TextContent.Trim())));
    }

    // --- Pause, Resume and Stop ----------------------------------------------------

    [Fact]
    public async Task Pause_sets_the_command_the_next_check_in_carries_and_Resume_lifts_it()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);

        var pane = context.Render();
        pane.WaitForElement("[data-testid='sessions-loop-pause']");

        Assert.True(pane.Find("[data-testid='sessions-loop-resume']").HasAttribute("disabled"));

        await pane.ClickAsync("[data-testid='sessions-loop-pause']");

        pane.WaitForAssertion(() =>
        {
            Assert.StartsWith("Paused", pane.Find("[data-testid='sessions-loop-asked']").TextContent.Trim(), StringComparison.Ordinal);
            Assert.True(pane.Find("[data-testid='sessions-loop-pause']").HasAttribute("disabled"));
            Assert.False(pane.Find("[data-testid='sessions-loop-resume']").HasAttribute("disabled"));
            Assert.StartsWith("Paused · ", pane.Find("[data-testid='sessions-loop-holds']").TextContent.Trim(), StringComparison.Ordinal);
        });

        Assert.Equal(LoopCommand.Pause, (await context.Register.GetAsync(DispatcherId, TestContext.Current.CancellationToken))!.Command);

        await pane.ClickAsync("[data-testid='sessions-loop-resume']");

        pane.WaitForAssertion(() => Assert.Equal("Resume asked", pane.Find("[data-testid='sessions-loop-asked']").TextContent.Trim().Split(" · ")[0]));
        Assert.Equal(LoopCommand.Resume, (await context.Register.GetAsync(DispatcherId, TestContext.Current.CancellationToken))!.Command);
    }

    [Fact]
    public async Task Stop_asks_first_and_sets_the_command_only_when_confirmed()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);

        var pane = context.Render();
        pane.WaitForElement("[data-testid='sessions-loop-stop']");

        await pane.ClickAsync("[data-testid='sessions-loop-stop']");

        Assert.Equal(LoopCommand.None, (await context.Register.GetAsync(DispatcherId, TestContext.Current.CancellationToken))!.Command);

        pane.WaitForElement("[data-testid='sessions-loop-stop-confirm']");
        await pane.ClickAsync("[data-testid='sessions-loop-stop-confirm']");

        pane.WaitForAssertion(() =>
        {
            Assert.StartsWith("Stop asked", pane.Find("[data-testid='sessions-loop-asked']").TextContent.Trim(), StringComparison.Ordinal);
            Assert.True(pane.Find("[data-testid='sessions-loop-stop']").HasAttribute("disabled"));
        });
        Assert.Equal(LoopCommand.Stop, (await context.Register.GetAsync(DispatcherId, TestContext.Current.CancellationToken))!.Command);
    }

    // --- The schedules that need the person ------------------------------------------

    [Fact]
    public async Task The_Scheduled_fold_says_how_many_need_you_and_opens_the_Schedules_page()
    {
        using var context = new Harness(
            Session("task-1", "Fix the importer", archived: false, lastActivity: Noon.AddMinutes(-1)),
            Session("routine-1", "Weekly update", archived: false, scheduledTask: "weekly-update", state: AgentSessionState.Finished));
        await context.ScheduleAsync("weekly-update", needsYou: true);
        await context.ScheduleAsync("issue-sweep", held: true);
        await context.ScheduleAsync("package-update", failed: true);

        var pane = context.Render(view: "open");

        pane.WaitForAssertion(() =>
        {
            var fold = pane.Find($"[data-group-key='{AgentSessionGroups.ScheduledKey}']");

            // Needs you and Held, the count the header's badge keeps: a failed run is not counted.
            Assert.Equal("2 need you", fold.QuerySelector("[data-testid='sessions-scheduled-needs-you']")!.TextContent.Trim());
            Assert.Equal("2", pane.Find("[data-testid='sessions-schedules-badge']").TextContent.Replace("need you", string.Empty, StringComparison.Ordinal).Trim());

            // The link is the fold trigger's sibling, never inside it.
            var link = fold.QuerySelector("[data-testid='sessions-scheduled-open-schedules']")!;
            Assert.Equal("Open Schedules", link.TextContent.Trim());
            Assert.Null(link.Closest("[data-testid='sessions-scheduled-fold']"));
        });

        await pane.ClickAsync("[data-testid='sessions-scheduled-open-schedules']");

        pane.WaitForAssertion(() =>
        {
            Assert.NotNull(pane.Find("[data-testid='schedules-page']"));
            Assert.Empty(pane.FindAll("[data-testid='sessions-list']"));
        });
    }

    [Fact]
    public async Task No_schedule_needing_you_leaves_the_fold_without_a_chip()
    {
        using var context = new Harness(
            Session("routine-1", "Change report", archived: false, scheduledTask: "change-report", state: AgentSessionState.Finished));
        await context.ScheduleAsync("change-report");

        var pane = context.Render(view: "open");

        pane.WaitForElement("[data-testid='sessions-scheduled-open-schedules']");
        Assert.Empty(pane.FindAll("[data-testid='sessions-scheduled-needs-you']"));
    }

    [Fact]
    public async Task In_the_Open_view_the_agents_lead_and_the_scheduled_runs_stay_folded_last()
    {
        using var context = new Harness(
            Session("task-1", "Fix the importer", archived: false, lastActivity: Noon.AddMinutes(-1)),
            Session(DispatcherId, "📡 SESSION DISPATCHER", archived: false, lastActivity: Noon.AddMinutes(-2)),
            Session("routine-1", "Weekly update", archived: false, scheduledTask: "weekly-update", state: AgentSessionState.Finished));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);
        await context.ScheduleAsync("weekly-update", needsYou: true);

        var pane = context.Render(view: "open");

        pane.WaitForAssertion(() =>
        {
            var keys = pane.FindAll("[data-testid='sessions-group']").Select(group => group.GetAttribute("data-group-key")).ToList();
            Assert.Equal(AgentSessionGroups.AgentsKey, keys[0]);
            Assert.Equal(AgentSessionGroups.ScheduledKey, keys[^1]);
            Assert.NotNull(pane.Find("[data-testid='sessions-scheduled-fold']"));
            Assert.Equal("1 needs you", pane.Find("[data-testid='sessions-scheduled-needs-you']").TextContent.Trim());
        });
    }

    [Fact]
    public void A_finished_loop_session_that_never_checked_in_reads_Not_running()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER", state: AgentSessionState.Finished));

        var pane = context.Render(view: "all");

        pane.WaitForAssertion(() =>
            Assert.Equal("Not running", pane.Find("[data-testid='sessions-loop-row-state']").TextContent.Trim()));
    }

    // --- Cancel requests on a Not running dispatcher -------------------------------------

    [Fact]
    public async Task A_Manager_stopped_with_requests_waiting()
    {
        // Given a Manager that reads Not running with two Requested requests
        // And no other Manager checking in
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER", state: AgentSessionState.Finished));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);
        var first = context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-10)));
        var second = context.Requests.Add(SessionRequests.ForPlan("loop-health", "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-5)));
        var pane = context.Render(view: "all");
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Not running", pane.Find("[data-testid='sessions-loop-state']").TextContent.Trim());
            Assert.Equal("2 requests wait for it.", pane.Find("[data-testid='sessions-loop-recover'] .sessions-loop__recover-line").TextContent.Trim());
        });

        // When the person presses Cancel requests and confirms
        await pane.ClickAsync("[data-testid='sessions-loop-cancel-requests']");
        pane.WaitForElement("[data-testid='sessions-loop-cancel-confirm']");
        await pane.ClickAsync("[data-testid='sessions-loop-cancel-confirm']");

        // Then both requests read Cancelled
        pane.WaitForAssertion(() => Assert.Equal(
            [SessionRequestState.Cancelled, SessionRequestState.Cancelled],
            new[] { State(context, first.Id), State(context, second.Id) }));
    }

    /// <summary>The state <paramref name="id"/> is stored in.</summary>
    private static SessionRequestState State(Harness context, Guid id) =>
        context.Requests.GetAsync(id, TestContext.Current.CancellationToken).GetAwaiter().GetResult()!.State;

    [Fact]
    public async Task Cancel_requests_cancels_nothing_until_the_person_confirms()
    {
        // Given a Not running Manager offering Cancel requests beside the command that starts it again
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER", state: AgentSessionState.Finished));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);
        var request = context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-10)));
        var pane = context.Render(view: "all");
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Cancel requests", pane.Find("[data-testid='sessions-loop-cancel-requests']").TextContent.Trim());
            Assert.NotNull(pane.Find("[data-testid='sessions-loop-command-copy']"));
        });

        // When the person presses Cancel requests and has not confirmed
        await pane.ClickAsync("[data-testid='sessions-loop-cancel-requests']");
        pane.WaitForElement("[data-testid='sessions-loop-cancel-confirm']");

        // Then the request still reads Requested
        Assert.Equal(SessionRequestState.Requested, (await context.Requests.GetAsync(request.Id, TestContext.Current.CancellationToken))!.State);
    }

    [Fact]
    public async Task Cancelling_the_requests_leaves_one_that_already_has_its_session()
    {
        // Given a Not running Manager with a Requested request and a Started one
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER", state: AgentSessionState.Finished));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);
        var waiting = context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-10)));
        var started = context.Requests.Add(SessionRequests.ForPlan("running", "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-30)) with { State = SessionRequestState.Started, SessionId = "child-1" });
        var pane = context.Render(view: "all");

        // When the person presses Cancel requests and confirms
        pane.WaitForElement("[data-testid='sessions-loop-cancel-requests']");
        await pane.ClickAsync("[data-testid='sessions-loop-cancel-requests']");
        pane.WaitForElement("[data-testid='sessions-loop-cancel-confirm']");
        await pane.ClickAsync("[data-testid='sessions-loop-cancel-confirm']");

        // Then the waiting request reads Cancelled, the Started one is left as it was,
        // and the loop's list keeps only the Started one
        pane.WaitForAssertion(() =>
        {
            Assert.Equal(SessionRequestState.Cancelled, State(context, waiting.Id));
            Assert.Empty(pane.FindAll("[data-testid='sessions-loop-cancel-requests']"));
            Assert.Equal(["plan"], pane.FindAll("[data-testid='sessions-loop-item']").Select(item => item.GetAttribute("data-kind")));
        });
        Assert.Equal(SessionRequestState.Started, (await context.Requests.GetAsync(started.Id, TestContext.Current.CancellationToken))!.State);
    }

    [Fact]
    public async Task Keeping_the_requests_cancels_nothing()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER", state: AgentSessionState.Finished));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);
        var request = context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-10)));

        var pane = context.Render(view: "all");
        pane.WaitForElement("[data-testid='sessions-loop-cancel-requests']");
        await pane.ClickAsync("[data-testid='sessions-loop-cancel-requests']");
        pane.WaitForElement("[data-testid='sessions-loop-cancel-keep']");
        await pane.ClickAsync("[data-testid='sessions-loop-cancel-keep']");

        Assert.Equal(SessionRequestState.Requested, (await context.Requests.GetAsync(request.Id, TestContext.Current.CancellationToken))!.State);
        Assert.NotNull(pane.Find("[data-testid='sessions-loop-cancel-requests']"));
    }

    [Theory]
    [InlineData(AgentSessionState.Finished, 0)]
    [InlineData(AgentSessionState.Running, 2)]
    public void Cancel_requests_is_offered_only_while_a_stopped_dispatcher_has_requests_waiting(AgentSessionState process, int waiting)
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER", state: process));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);

        for (var i = 0; i < waiting; i++)
        {
            context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-10 + i)));
        }

        var pane = context.Render(view: "all");

        pane.WaitForElement("[data-testid='sessions-loop-state']");
        Assert.Empty(pane.FindAll("[data-testid='sessions-loop-cancel-requests']"));
    }

    [Fact]
    public async Task An_old_dispatcher_that_was_replaced_offers_no_cancel_while_the_new_one_runs()
    {
        using var context = new Harness(
            Session("dispatcher-old", "📡 SESSION DISPATCHER", state: AgentSessionState.Finished, lastActivity: Noon.AddHours(-2)),
            Session(DispatcherId, "📡 SESSION DISPATCHER", lastActivity: Noon.AddMinutes(-1)));
        context.CheckIn("dispatcher-old", LoopKind.Dispatcher, at: Noon.AddHours(-2));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, at: Noon.AddMinutes(-1));
        context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-10)));

        var pane = context.Render(view: "all");
        pane.WaitForElement("[data-testid='sessions-row'][data-row-key*='dispatcher-old']");
        await pane.ClickAsync("[data-testid='sessions-row'][data-row-key*='dispatcher-old']");

        // The requests are the live dispatcher's to claim and start.
        pane.WaitForAssertion(() => Assert.Equal("Not running", pane.Find("[data-testid='sessions-loop-state']").TextContent.Trim()));
        Assert.Empty(pane.FindAll("[data-testid='sessions-loop-cancel-requests']"));
    }

    [Fact]
    public void A_forgotten_dispatcher_the_session_list_no_longer_holds_does_not_hide_the_cancel()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER", state: AgentSessionState.Finished));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, at: Noon.AddMinutes(-20));

        // Checked in hours ago from a session the list has since dropped: it reads Stalled
        // by its check-ins alone, and nothing says it still runs.
        context.CheckIn("dispatcher-forgotten", LoopKind.Dispatcher, at: Noon.AddHours(-5));
        context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-10)));

        var pane = context.Render(view: "all");

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='sessions-loop-cancel-requests']")));
    }

    // --- See usage on a Holding dispatcher --------------------------------------------------

    [Fact]
    public async Task A_holding_dispatcher_names_its_limit_and_offers_See_usage()
    {
        var opened = 0;
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Holding);
        context.Capacity = new CapacityReading(1, 84, 34, 11.6, CapacityLimits.Default);

        var pane = context.Render(seeUsage: () => opened++);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Holding", pane.Find("[data-testid='sessions-loop-state']").TextContent.Trim());
            Assert.Equal("Plan usage is 84%, over the 80% limit.", pane.Find("[data-testid='sessions-loop-holding'] .sessions-loop__recover-line").TextContent.Trim());
            Assert.Equal("See usage", pane.Find("[data-testid='sessions-loop-see-usage']").TextContent.Trim());
        });

        await pane.ClickAsync("[data-testid='sessions-loop-see-usage']");

        pane.WaitForAssertion(() => Assert.Equal(1, opened));
    }

    [Fact]
    public void See_usage_is_not_offered_where_the_window_has_nowhere_to_show_usage_or_the_loop_is_listening()
    {
        using var holding = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        holding.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Holding);

        var pane = holding.Render();
        pane.WaitForElement("[data-testid='sessions-loop-state']");
        Assert.Empty(pane.FindAll("[data-testid='sessions-loop-see-usage']"));

        // What holds it is still said: only the way to the usage goes.
        Assert.NotNull(pane.Find("[data-testid='sessions-loop-holding'] .sessions-loop__recover-line"));

        using var listening = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        listening.CheckIn(DispatcherId, LoopKind.Dispatcher);

        var other = listening.Render(seeUsage: () => { });
        other.WaitForElement("[data-testid='sessions-loop-state']");
        Assert.Empty(other.FindAll("[data-testid='sessions-loop-see-usage']"));
    }

    [Fact]
    public async Task See_usage_on_the_surface_opens_Insights_on_its_Sessions_tab()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Holding);
        var navigator = new SurfaceNavigator();
        var requests = new List<SurfaceRequest>();
        navigator.ShowRequested += requests.Add;

        var surface = context.RenderSurface(navigator, offersInsights: true);
        surface.WaitForElement("[data-testid='sessions-loop-see-usage']");
        await surface.ClickAsync("[data-testid='sessions-loop-see-usage']");

        Assert.Single(requests);
        var request = requests[0];
        Assert.Equal("insights", request.SurfaceId);
        Assert.Equal("sessions", request.Value("tab"));
    }

    /// <summary>The surface can redraw while its window closes, when the window's services can no
    /// longer be asked for anything. The ways to the other views stay.</summary>
    [Theory]
    [InlineData("insights", "sessions-loop-see-usage")]
    [InlineData("changes", "sessions-row-changes")]
    public async Task The_surface_still_offers_the_way_to_another_view_once_the_windows_services_are_gone(string offered, string way)
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Holding);
        var window = new ClosingWindow();
        var surface = context.RenderSurface(window, offered);
        surface.WaitForElement($"[data-testid='{way}']");

        window.Close();
        surface.Render();

        Assert.NotNull(surface.Find($"[data-testid='{way}']"));
        await context.AssertNoRedrawFailedAsync();
    }

    [Fact]
    public void The_surface_offers_no_See_usage_while_Insights_is_off()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Holding);

        var surface = context.RenderSurface(new SurfaceNavigator(), offersInsights: false);

        surface.WaitForAssertion(() => Assert.Equal("Holding", surface.Find("[data-testid='sessions-loop-state']").TextContent.Trim()));
        Assert.Empty(surface.FindAll("[data-testid='sessions-loop-see-usage']"));
    }

    [Theory]
    [InlineData(3, 10.0, 10.0, 20.0, "3 of 3 sessions are working, the limit.")]
    [InlineData(1, 10.0, 91.0, 2.4, "CPU is 91%, over the 80% limit; free memory is 2 GB, under the 4 GB it keeps.")]
    public void The_holding_line_names_every_limit_reached(int working, double usage, double cpu, double free, string line) =>
        Assert.Equal(line, LoopSessionView.HoldingLine(new CapacityReading(working, usage, cpu, free, CapacityLimits.Default)));

    [Fact]
    public void A_holding_line_with_no_limit_measured_says_what_it_holds() =>
        Assert.Equal("It holds the waiting requests until a limit leaves room.", LoopSessionView.HoldingLine(null));

    // --- The loop's facts ------------------------------------------------------------------

    [Fact]
    public async Task A_dispatchers_detail_shows_its_last_check_in_how_long_it_has_run_and_what_it_dispatched_today()
    {
        using var context = new Harness(
            Session(DispatcherId, "📡 SESSION DISPATCHER"),
            Session("child-today", "Fix the importer", lastActivity: Noon.AddMinutes(-1), startedAt: Noon.AddHours(-1)),
            Session("child-asked-yesterday", "Add the export", lastActivity: Noon.AddMinutes(-2), startedAt: Noon.AddHours(-2)));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, at: Noon.AddSeconds(-40));
        context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddHours(-1)) with { State = SessionRequestState.Started, SessionId = "child-today" });
        context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddDays(-1)) with { State = SessionRequestState.Linked, SessionId = "child-asked-yesterday" });
        context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddDays(-1)) with { State = SessionRequestState.Linked, SessionId = "gone-from-the-list" });
        context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-5)));

        var pane = context.Render();
        pane.WaitForElement("[data-testid='sessions-row']");
        await pane.InvokeAsync(() => pane.FindAll("[data-testid='sessions-row']").First(row => row.TextContent.Contains("DISPATCHER", StringComparison.Ordinal)).ClickAsync(new()));

        pane.WaitForAssertion(() =>
        {
            var facts = pane.Find("[data-testid='sessions-detail'] [data-testid='sessions-facts']");
            Assert.Equal(
                ["Repository", "Machine", "Last check-in", "Running for", "Dispatched today"],
                facts.QuerySelectorAll("dt").Select(term => term.TextContent.Trim()));
            Assert.Equal("40 s ago", facts.QuerySelector("[data-testid='sessions-fact-check-in']")!.TextContent.Trim());
            Assert.Equal("3 h", facts.QuerySelector("[data-testid='sessions-fact-running-for']")!.TextContent.Trim());

            // Started today, or asked for yesterday and started today; not one started yesterday.
            Assert.Equal("2 sessions", facts.QuerySelector("[data-testid='sessions-fact-dispatched']")!.TextContent.Trim());

            // The generic session facts say nothing about whether a loop does its job.
            Assert.Null(facts.QuerySelector("[data-testid='sessions-fact-model']"));
            Assert.Null(facts.QuerySelector("[data-testid='sessions-branch']"));
        });
    }

    [Fact]
    public void A_stopped_brain_tenders_facts_say_how_long_it_ran_and_count_no_dispatches()
    {
        using var context = new Harness(Session(TenderId, "🧠 BRAIN TENDER", state: AgentSessionState.Finished, lastActivity: Noon.AddMinutes(-30)));

        var pane = context.Render(view: "all");

        pane.WaitForAssertion(() =>
        {
            var facts = pane.Find("[data-testid='sessions-detail'] [data-testid='sessions-facts']");
            Assert.Equal(["Repository", "Machine", "Last check-in", "Ran for"], facts.QuerySelectorAll("dt").Select(term => term.TextContent.Trim()));
            Assert.Equal("None yet", facts.QuerySelector("[data-testid='sessions-fact-check-in']")!.TextContent.Trim());
            Assert.Equal("2 h 30 min", facts.QuerySelector("[data-testid='sessions-fact-running-for']")!.TextContent.Trim());
        });
    }

    // --- The pane re-reads the loops on its own (QA finding F5) ---------------------------------

    [Fact]
    public void A_loop_rows_chip_follows_a_new_check_in_on_the_panes_own_timer()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Holding, at: Noon.AddSeconds(-10));

        var pane = context.Render();
        pane.WaitForAssertion(() => Assert.Equal("Holding", pane.Find("[data-testid='sessions-loop-row-state']").TextContent.Trim()));

        // The loop checks in again, Listening this time; nobody clicks anything.
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Listening, at: Noon.AddSeconds(20));
        context.Advance(SessionsPane.LoopRefreshInterval);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Listening", pane.Find("[data-testid='sessions-loop-row-state']").TextContent.Trim());
            Assert.Equal("checked in 10 s ago", pane.Find("[data-testid='sessions-loop-row-check-in']").TextContent.Trim());
        });
    }

    [Fact]
    public async Task A_dispatch_wait_moves_the_rows_check_in_on_the_panes_own_timer_and_keeps_its_state()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Holding, at: Noon.AddMinutes(-20));

        var pane = context.Render();
        pane.WaitForAssertion(() => Assert.Equal("checked in 20 min ago", pane.Find("[data-testid='sessions-loop-row-check-in']").TextContent.Trim()));

        // The Manager's long poll counts as a check-in with only the time: the row's age
        // follows it on the next tick, and what the last full check-in said stands.
        await context.Register.RecordWaitAsync(DispatcherId, Noon.AddSeconds(10), TestContext.Current.CancellationToken);
        context.Advance(SessionsPane.LoopRefreshInterval);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("checked in 20 s ago", pane.Find("[data-testid='sessions-loop-row-check-in']").TextContent.Trim());
            Assert.Equal("Holding", pane.Find("[data-testid='sessions-loop-row-state']").TextContent.Trim());
        });
    }

    [Fact]
    public void The_timer_stops_with_the_pane()
    {
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher);

        var pane = context.Render();
        pane.WaitForElement("[data-testid='sessions-loop-row-state']");
        var timer = Assert.Single(context.Timers);
        Assert.False(timer.Disposed);
        var reads = context.Lists;

        context.DisposeComponents();
        context.Advance(SessionsPane.LoopRefreshInterval * 3);

        Assert.True(timer.Disposed);
        Assert.Equal(reads, context.Lists);
    }

    // --- The loop requirements, case by case -------------------------------------------

    private static string RowState(IRenderedComponent<SessionsPane> pane) =>
        pane.Find("[data-testid='sessions-loop-row-state']").TextContent.Trim();

    [Fact]
    public async Task A_Manager_waits_for_requests()
    {
        // Given a Manager whose wait call reached Backlog 40 seconds ago, its last check_in
        // 20 minutes back, past its 5-minute heartbeat: without the wait it would read Stalled
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Listening, heartbeatMinutes: 5, at: Noon.AddMinutes(-20));
        await context.Register.RecordWaitAsync(DispatcherId, Noon.AddSeconds(-40), TestContext.Current.CancellationToken);

        // When the person opens the Sessions list
        var pane = context.Render();

        // Then its row in the Agents section reads Listening
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Listening", RowState(pane));
            Assert.Equal("checked in 40 s ago", pane.Find("[data-testid='sessions-loop-row-check-in']").TextContent.Trim());
        });
    }

    [Fact]
    public void Usage_is_over_the_limit()
    {
        // Given a Manager with a usage limit of 80% and three requests waiting
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        for (var i = 0; i < 3; i++) context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-5)));

        // When plan usage reads 84% at its check-in
        context.CheckIn(
            DispatcherId,
            LoopKind.Dispatcher,
            activity: LoopActivity.Listening,
            limits: new CapacityLimits(3, 80, 80, 4),
            reading: new CapacityReading(1, 84, 30, 12, new CapacityLimits(3, 80, 80, 4)),
            workWaiting: 3);
        var pane = context.Render();

        // Then it reads Holding and names the usage limit
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("Holding", RowState(pane));
            Assert.Equal("Plan usage is 84%, over the 80% limit.", pane.Find("[data-testid='sessions-loop-row-holding']").TextContent.Trim());
        });
    }

    [Fact]
    public async Task A_Manager_that_only_waits_after_a_hold()
    {
        // Given a Manager with a 5-minute heartbeat that checked in Holding at noon
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Holding, heartbeatMinutes: 5, at: Noon.AddMinutes(-6));

        // When its wait call reaches Backlog at 12:06 and it sends no check_in
        await context.Register.RecordWaitAsync(DispatcherId, Noon, TestContext.Current.CancellationToken);
        var pane = context.Render();

        // Then it reads Listening
        pane.WaitForAssertion(() => Assert.Equal("Listening", RowState(pane)));
    }

    [Fact]
    public void A_reading_that_cannot_decide()
    {
        // Given a Manager whose CPU reads unavailable and whose other figures have room
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));

        // When it checks in saying it holds
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Holding, reading: new CapacityReading(1, 30, null, 12, CapacityLimits.Default), workWaiting: 2);
        var pane = context.Render();

        // Then it reads Holding
        pane.WaitForAssertion(() => Assert.Equal("Holding", RowState(pane)));
    }

    [Fact]
    public void A_reading_with_room()
    {
        // Given a Manager whose four figures all read within its limits
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER"));
        context.Requests.Add(SessionRequests.ForEntry(Guid.NewGuid(), "JSdotNet/Backlog", @"D:\Repos\Backlog", Noon.AddMinutes(-5)));

        // When it checks in saying it holds with requests waiting
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, activity: LoopActivity.Holding, reading: new CapacityReading(1, 30, 20, 12, CapacityLimits.Default), workWaiting: 1);
        var pane = context.Render();

        // Then it reads Listening
        pane.WaitForAssertion(() => Assert.Equal("Listening", RowState(pane)));
    }

    [Fact]
    public void A_hung_loop()
    {
        // Given a Manager with a 30-minute heartbeat whose session still has a process
        using var context = new Harness(Session(DispatcherId, "📡 SESSION DISPATCHER", state: AgentSessionState.Running));

        // When 41 minutes pass with no check-in
        context.CheckIn(DispatcherId, LoopKind.Dispatcher, heartbeatMinutes: 30, at: Noon.AddMinutes(-41));
        var pane = context.Render(view: "all");

        // Then it reads Stalled
        pane.WaitForAssertion(() => Assert.Equal("Stalled", RowState(pane)));
    }

    // --- Helpers ---------------------------------------------------------------------

    /// <summary>A capacity tile's label, figure and footnote.</summary>
    private static (string Label, string Value, string Footnote) Tile(AngleSharp.Dom.IElement tiles, string testId)
    {
        var tile = tiles.QuerySelector($"[data-testid='{testId}']")!;

        return (
            tile.QuerySelector(".metric-tile__label")!.TextContent.Trim(),
            tile.QuerySelector(".metric-tile__value")!.TextContent.Trim(),
            tile.QuerySelector(".metric-tile__footnote")!.TextContent.Trim());
    }

    private static AgentSession Session(
        string id,
        string title,
        AgentSessionState state = AgentSessionState.Running,
        DateTimeOffset? lastActivity = null,
        bool? archived = null,
        string? scheduledTask = null,
        DateTimeOffset? startedAt = null) =>
        new AgentSession(
            Id: id,
            Kind: AgentSessionKind.Claude,
            EnvironmentId: "tower",
            Environment: "DEV-TOWER",
            Title: title,
            WorkingFolder: $@"D:\Repos\Backlog\.claude\worktrees\{id}",
            Repository: "JSdotNet/Backlog",
            Branch: "main",
            StartedAt: startedAt ?? Noon.AddHours(-3),
            LastActivityAt: lastActivity ?? Noon.AddMinutes(-3),
            State: state,
            TurnCount: 4,
            Origin: AgentSessionOrigin.Local)
        {
            Archived = archived,
            ScheduledTask = scheduledTask
        };

    /// <summary>A bUnit context composed the way the desktop composes the pane, with the
    /// loop, schedule, queue and question stores held in memory against a pinned clock.</summary>
    private sealed class Harness : IDisposable
    {
        private readonly BunitContext _context = new();
        private readonly IReadOnlyList<AgentSession> _sessions;
        private readonly FakeTimeProvider _clock = new(Noon);
        private readonly TrackingClock _paneClock;

        public Harness(params AgentSession[] sessions)
        {
            _sessions = sessions;
            Register = new InMemoryLoopRegister(_clock);
            _counted = new CountingLoopRegister(Register);
            _paneClock = new TrackingClock(_clock);
            Requests = new InMemorySessionRequestStore(_clock);
        }

        private readonly CountingLoopRegister _counted;

        public InMemoryLoopRegister Register { get; }

        /// <summary>The timers the pane created on its clock.</summary>
        public IReadOnlyList<TrackedTimer> Timers => _paneClock.Timers;

        /// <summary>How many times the pane listed the Loop Register.</summary>
        public int Lists => _counted.Lists;

        /// <summary>Moves the pinned clock on, firing any timer due by then.</summary>
        public void Advance(TimeSpan by) => _clock.Advance(by);

        /// <summary>Disposes the rendered pane, as closing the takeover does.</summary>
        public void DisposeComponents() => _context.DisposeComponentsAsync().GetAwaiter().GetResult();
        public InMemoryScheduleRegister Schedules { get; } = new();
        public InMemorySessionRequestStore Requests { get; }
        public HeldWaitingQuestions Questions { get; } = new();
        public CapacityReading? Capacity { get; set; }

        /// <summary>The project managers' digest the pane reads; none composed while null.</summary>
        public IProjectManagerDigest? Digest { get; set; }

        public void CheckIn(
            string sessionId,
            LoopKind kind,
            LoopActivity activity = LoopActivity.Listening,
            int heartbeatMinutes = 30,
            LoopHeldWork? held = null,
            DateTimeOffset? at = null,
            CapacityLimits? limits = null,
            CapacityReading? reading = null,
            int workWaiting = 0,
            string? repository = null,
            string? accountFolder = null) =>
            Register.CheckInAsync(LoopSessions.CheckIn(sessionId, kind, activity, heartbeatMinutes, held ?? LoopHeldWork.None, at ?? Noon.AddMinutes(-1)) with
            {
                Limits = limits ?? CapacityLimits.Default,
                Reading = reading,
                WorkWaiting = workWaiting,
                Repository = repository,
                AccountFolder = accountFolder
            }).GetAwaiter().GetResult();

        public async Task ScheduleAsync(string scheduleId, bool needsYou = false, bool failed = false, bool held = false)
        {
            var run = $"run-{scheduleId}";

            await Schedules.RecordAsync(new ScheduledRunReport(scheduleId, scheduleId, "JSdotNet/Backlog", null, run, ScheduledRunEvent.Started), Noon.AddHours(-2), TestContext.Current.CancellationToken);

            var report = failed
                ? new ScheduledRunReport(scheduleId, null, null, null, run, ScheduledRunEvent.Failed, Verdict: "The build broke.")
                : held
                    ? new ScheduledRunReport(scheduleId, null, null, null, run, ScheduledRunEvent.Skipped, HeldBy: "run-earlier")
                    : new ScheduledRunReport(scheduleId, null, null, null, run, ScheduledRunEvent.Finished, Verdict: "ok", NeedsYou: needsYou ? ["Review two pull requests."] : []);

            await Schedules.RecordAsync(report, Noon.AddHours(-1), TestContext.Current.CancellationToken);
        }

        /// <summary>The pane as the shell shows it: the Sessions surface, with the window's
        /// navigator and a catalog that offers the Dashboard or not.</summary>
        public IRenderedComponent<SessionsSurface> RenderSurface(ISurfaceNavigator navigator, bool offersInsights)
        {
            Compose();
            _context.Services.AddSingleton(navigator);
            _context.Services.AddSingleton<ISurfaceCatalog>(offersInsights ? new Catalog("insights") : new Catalog());

            return _context.Render<SessionsSurface>();
        }

        /// <summary>The surface in <paramref name="window"/>, whose navigator goes with it, with a
        /// catalog that offers the one view.</summary>
        public IRenderedComponent<SessionsSurface> RenderSurface(ClosingWindow window, string offered)
        {
            Compose();
            window.Add<ISurfaceNavigator>(_context.Services, new SurfaceNavigator());
            _context.Services.AddSingleton<ISurfaceCatalog>(new Catalog(offered));

            return _context.Render<SessionsSurface>();
        }

        public Task AssertNoRedrawFailedAsync() => ClosingWindow.AssertNoRedrawFailedAsync(_context);

        public IRenderedComponent<SessionsPane> Render(string view = "live", Action? seeUsage = null)
        {
            Compose();

            var pane = seeUsage is null
                ? _context.Render<SessionsPane>()
                : _context.Render<SessionsPane>(parameters => parameters.Add(p => p.OnSeeUsage, seeUsage));

            if (view != "live")
            {
                pane.WaitForElement($"[data-testid='sessions-view-{view}']");
                pane.ClickAsync($"[data-testid='sessions-view-{view}']").GetAwaiter().GetResult();
            }

            return pane;
        }

        /// <summary>The account the pane last asked a reading for.</summary>
        public PlanUsageAccount? MeasuredFor { get; private set; }

        private void Compose()
        {
            _context.JSInterop.Mode = JSRuntimeMode.Loose;
            var source = new StubSessionSource(_sessions);
            _context.Services.AddSingleton<TimeProvider>(_paneClock);
            _context.Services.AddSingleton<IAgentSessionSource>(source);
            _context.Services.AddSingleton<IDeliveryRunSource>(new SessionsPaneTests.StubRunSource([], []));
            _context.Services.AddSingleton<ILoopRegister>(_counted);
            _context.Services.AddSingleton(new LoopSessionMonitor(_counted, source, _clock));
            _context.Services.AddSingleton<ISessionRequestStore>(Requests);
            _context.Services.AddSingleton<IWaitingQuestionStore>(Questions);
            _context.Services.AddSingleton<ICapacityReader>(new FixedCapacity(this));
            _context.Services.AddSingleton<IScheduleRegister>(Schedules);
            if (Digest is not null) _context.Services.AddSingleton(Digest);
        }

        public void Dispose() => _context.Dispose();

        /// <summary>A catalog that offers the views named, or nothing.</summary>
        private sealed class Catalog(params string[] offered) : ISurfaceCatalog
        {
            public IReadOnlyList<ShellSurface> Surfaces { get; } =
                [.. offered.Select(id => new ShellSurface(id, id, ShellSurfaceGroup.Takeover, 50, typeof(object)))];

            public bool TryGet(string surfaceId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ShellSurface? surface)
            {
                surface = Surfaces.FirstOrDefault(candidate => candidate.Id == surfaceId);
                return surface is not null;
            }
        }

        /// <summary>The pinned clock, remembering every timer created on it.</summary>
        private sealed class TrackingClock(FakeTimeProvider inner) : TimeProvider
        {
            private readonly List<TrackedTimer> _timers = [];

            public IReadOnlyList<TrackedTimer> Timers { get { lock (_timers) return [.. _timers]; } }

            public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();

            public override TimeZoneInfo LocalTimeZone => inner.LocalTimeZone;

            public override long TimestampFrequency => inner.TimestampFrequency;

            public override long GetTimestamp() => inner.GetTimestamp();

            public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
            {
                var timer = new TrackedTimer(inner.CreateTimer(callback, state, dueTime, period));
                lock (_timers) _timers.Add(timer);
                return timer;
            }
        }

        /// <summary>The register, counting how often it is listed.</summary>
        // Differs from InMemoryLoopRegister: wraps another register and counts the listings.
        private sealed class CountingLoopRegister(ILoopRegister inner) : ILoopRegister
        {
            private int _lists;

            public int Lists => Volatile.Read(ref _lists);

            public Task<LoopSession> CheckInAsync(LoopCheckIn checkIn, CancellationToken cancellationToken = default) => inner.CheckInAsync(checkIn, cancellationToken);

            public Task<LoopSession?> RecordWaitAsync(string sessionId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
                inner.RecordWaitAsync(sessionId, at, cancellationToken);

            public Task<LoopSession?> GetAsync(string sessionId, CancellationToken cancellationToken = default) => inner.GetAsync(sessionId, cancellationToken);

            public Task<IReadOnlyList<LoopSession>> ListAsync(CancellationToken cancellationToken = default)
            {
                Interlocked.Increment(ref _lists);
                return inner.ListAsync(cancellationToken);
            }

            public Task<LoopSession?> SetCommandAsync(string sessionId, LoopCommand command, CancellationToken cancellationToken = default) =>
                inner.SetCommandAsync(sessionId, command, cancellationToken);
        }

        private sealed class FixedCapacity(Harness harness) : ICapacityReader
        {
            public Task<CapacityReading> ReadAsync(CapacityLimits limits, string? dispatcher = null, PlanUsageAccount? account = null, CancellationToken cancellationToken = default)
            {
                harness.MeasuredFor = account;
                return Task.FromResult(harness.Capacity ?? new CapacityReading(null, null, null, null, limits));
            }
        }
    }

    /// <summary>A timer that says whether it was disposed.</summary>
    private sealed class TrackedTimer(ITimer inner) : ITimer
    {
        public bool Disposed { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period) => inner.Change(dueTime, period);

        public void Dispose()
        {
            Disposed = true;
            inner.Dispose();
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return inner.DisposeAsync();
        }
    }
}
