using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.UI.Goals;
using Backlog.Modules.Work.UI.Tasks;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// The Tasks list's plan rail (local ADR 0097 §13;
/// <c>.devbook/domain/work/requirements.task.md#plans-view</c>): always drawn beside the list
/// with no switch, opening on Now, across plans; its items in order with their counts,
/// Without plan last; each plan's progress and run state; one rail item selected at a
/// time; the list's controls, New entry and Import above or beside every rail view; and
/// the plan chips leaving the tag strip.
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class PlanRailTests
{
    private const string Backlog = "JSdotNet/Backlog";

    private static async Task<(TasksPaneHost Host, TasksPlanSessionRequestTests.FakePlanTagSessionRequests Queue)> HostAsync()
    {
        var host = await TasksPaneHost.CreateAsync(Backlog);

        // +alpha: 1 of 4 done, one in a session, one ready.
        await host.WriteEntryAsync("# Wire it +alpha\n`task` `!done` `completed:2026-09-22`\n");
        await host.WriteEntryAsync("# Build it +alpha\n`task` `!in-progress`\n");
        await host.WriteEntryAsync("# Test it @bob +alpha\n`task` `!ready`\n");
        await host.WriteEntryAsync("# Ship it +alpha\n`task` `!draft`\n");
        // +beta: queued, nothing done.
        await host.WriteEntryAsync("# Plan it +beta\n`task` `!ready`\n");
        // +gamma: all drafts.
        await host.WriteEntryAsync("# Sketch it +gamma\n`task` `!draft`\n");
        // +delta: one blocked, nothing else ready.
        await host.WriteEntryAsync("# Fix the roof +delta\n`task` `!ready` `blocked:2026-10-05`\n");
        // +epsilon: running.
        await host.WriteEntryAsync("# Run it +epsilon\n`task` `!in-progress`\n");
        // Unplanned: two open, one done.
        await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `#docs`\n");
        await host.WriteEntryAsync("# Renew the certificate\n`task` `!draft`\n");
        await host.WriteEntryAsync("# Filed it\n`task` `!done` `completed:2026-09-20`\n");
        await host.State.SelectAsync(null);

        var queue = new TasksPlanSessionRequestTests.FakePlanTagSessionRequests();
        queue.Open["beta"] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Requested, Backlog, DateTimeOffset.UnixEpoch, QueuePosition: 0);
        queue.Open["epsilon"] = new EntrySessionRequest(Guid.NewGuid(), EntrySessionRequestState.Started, Backlog, DateTimeOffset.UnixEpoch);
        host.Context.Services.AddSingleton<IPlanTagSessionRequests>(queue);
        // The pane's today must be the local date the myday: stamps below are written
        // for; a FakeTimeProvider reads local time in UTC unless told otherwise.
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        clock.SetLocalTimeZone(TimeZoneInfo.Local);
        host.Context.Services.AddSingleton<TimeProvider>(clock);

        return (host, queue);
    }

    private static IRenderedComponent<TasksPane> RenderPlans(TasksPaneHost host) =>
        host.Context.Render<TasksPane>(parameters => parameters.Add(pane => pane.GroupsByPlan, true));

    private static string Text(AngleSharp.Dom.IElement element) => element.TextContent.Trim();

    [Fact]
    public async Task The_list_always_draws_the_rail_with_no_switch_and_opens_on_Now_across_plans()
    {
        var (host, _) = await HostAsync();
        using var _host = host;

        var pane = RenderPlans(host);

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='list-grouping']"));
            Assert.NotNull(pane.Find("[data-testid='plan-rail']"));
            Assert.Contains("backlog-list--plans", pane.Find(".backlog-list").ClassList);
            Assert.Equal("true", pane.Find("[data-testid='plan-rail-now']").GetAttribute("aria-pressed"));
            Assert.True(host.State.NowAcrossPlansOnly);
            // Only the plan entries in a session.
            Assert.Equal(["Build it +alpha", "Run it +epsilon"], host.State.FilteredRows.Select(row => row.PreviewTitle).Order());
        });
    }

    [Fact]
    public async Task The_rail_opens_on_Now_once_so_a_pane_drawn_again_keeps_what_was_selected()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var first = RenderPlans(host);
        first.Find("[data-testid='plan-rail-plan'][data-plan='beta']").Click();
        first.WaitForAssertion(() => Assert.Equal("+beta", host.State.SelectedPlan));

        var again = RenderPlans(host);

        again.WaitForAssertion(() =>
        {
            Assert.Equal("+beta", host.State.SelectedPlan);
            Assert.False(host.State.NowAcrossPlansOnly);
            Assert.Equal("true", again.Find("[data-testid='plan-rail-plan'][data-plan='beta']").GetAttribute("aria-pressed"));
        });
    }

    [Fact]
    public async Task A_pane_that_offers_no_rail_and_the_Board_draw_none()
    {
        var (host, _) = await HostAsync();
        using var _host = host;

        var list = host.Render();
        Assert.Empty(list.FindAll("[data-testid='plan-rail']"));
        Assert.False(host.State.NowAcrossPlansOnly);

        list.Render(parameters => parameters
            .Add(pane => pane.Layout, TasksLayout.Board)
            .Add(pane => pane.GroupsByPlan, true));

        Assert.Empty(list.FindAll("[data-testid='list-grouping']"));
        Assert.Empty(list.FindAll("[data-testid='plan-rail']"));
        Assert.False(host.State.NowAcrossPlansOnly);
    }

    [Fact]
    public async Task The_rail_lists_Now_each_plan_and_Without_plan_in_order_with_their_counts()
    {
        var (host, _) = await HostAsync();
        using var _host = host;

        var pane = RenderPlans(host);

        pane.WaitForAssertion(() =>
        {
            var items = pane.FindAll("[data-testid='plan-rail'] .plan-rail__item");
            Assert.Equal(
                ["plan-rail-now", "plan-rail-plan", "plan-rail-plan", "plan-rail-plan", "plan-rail-plan", "plan-rail-plan", "plan-rail-without-plan"],
                items.Select(item => item.GetAttribute("data-testid")));
            Assert.Equal("Plans · 5", Text(pane.Find("[data-testid='plan-rail-heading']")));
            Assert.Equal("2", Text(pane.Find("[data-testid='plan-rail-now'] [data-testid='plan-rail-count']")));
            Assert.Equal(
                ["alpha", "beta", "delta", "epsilon", "gamma"],
                pane.FindAll("[data-testid='plan-rail-plan']").Select(plan => plan.GetAttribute("data-plan")));
            // The two open unplanned entries; the finished one is not counted.
            Assert.Equal("2", Text(pane.Find("[data-testid='plan-rail-without-plan'] [data-testid='plan-rail-count']")));
        });
    }

    [Fact]
    public async Task Without_plan_lists_only_the_open_entries_in_no_plan_and_pressing_it_again_shows_every_entry()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var pane = RenderPlans(host);

        pane.Find("[data-testid='plan-rail-without-plan']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.True(host.State.WithoutPlanOnly);
            Assert.False(host.State.NowAcrossPlansOnly);
            Assert.Equal("true", pane.Find("[data-testid='plan-rail-without-plan']").GetAttribute("aria-pressed"));
            Assert.Equal("false", pane.Find("[data-testid='plan-rail-now']").GetAttribute("aria-pressed"));
            Assert.Equal(["Renew the certificate", "Write the runbook"], host.State.FilteredRows.Select(row => row.PreviewTitle).Order());
        });

        pane.Find("[data-testid='plan-rail-without-plan']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.False(host.State.WithoutPlanOnly);
            Assert.False(host.State.NowAcrossPlansOnly);
            Assert.Null(host.State.SelectedPlan);
            Assert.Empty(pane.FindAll("[data-testid='plan-rail'] [aria-pressed='true']"));
            Assert.Equal(host.State.ScopedRows.Count, host.State.FilteredRows.Count);
        });
    }

    [Fact]
    public async Task One_rail_item_at_a_time_a_plan_lets_go_of_Without_plan_and_Without_plan_of_the_plan()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var pane = RenderPlans(host);

        pane.Find("[data-testid='plan-rail-plan'][data-plan='alpha']").Click();
        pane.WaitForAssertion(() => Assert.Equal("+alpha", host.State.SelectedPlan));

        pane.Find("[data-testid='plan-rail-without-plan']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.True(host.State.WithoutPlanOnly);
            Assert.Null(host.State.SelectedPlan);
            Assert.Equal("false", pane.Find("[data-testid='plan-rail-plan'][data-plan='alpha']").GetAttribute("aria-pressed"));
        });

        pane.Find("[data-testid='plan-rail-plan'][data-plan='alpha']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.False(host.State.WithoutPlanOnly);
            Assert.Equal("+alpha", host.State.SelectedPlan);
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("now")]
    [InlineData("alpha")]
    [InlineData("without")]
    public async Task The_list_controls_New_entry_and_Import_stay_in_every_rail_view(string? item)
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var pane = RenderPlans(host);

        switch (item)
        {
            case null: pane.Find("[data-testid='plan-rail-now']").Click(); break;
            case "alpha": pane.Find("[data-testid='plan-rail-plan'][data-plan='alpha']").Click(); break;
            case "without": pane.Find("[data-testid='plan-rail-without-plan']").Click(); break;
        }

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(item is null ? 0 : 1, pane.FindAll("[data-testid='plan-rail'] [aria-pressed='true']").Count);
            Assert.NotNull(pane.Find("[data-testid='flat-quick-views']"));
            Assert.NotEmpty(pane.FindAll("[data-testid='flat-status-tab']"));
            Assert.NotNull(pane.Find("[data-testid='flat-type-menu']"));
            Assert.NotNull(pane.Find("[data-testid='flat-source-menu']"));
            Assert.NotNull(pane.Find("[data-testid='flat-tag-menu']"));
            Assert.NotNull(pane.Find("[data-testid='sort-by-status']"));
            Assert.NotNull(pane.Find("[data-testid='flat-select-new-plan']"));
            Assert.NotNull(pane.Find("[data-testid='new-entry-button']"));
            Assert.NotNull(pane.Find("[data-testid='import-plan-open']"));
        });
    }

    [Fact]
    public async Task A_new_entry_made_with_a_plan_selected_carries_the_plans_tag()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var pane = RenderPlans(host);
        pane.Find("[data-testid='plan-rail-plan'][data-plan='beta']").Click();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='plan-expanded']")));

        pane.Find("[data-testid='new-entry-button']").Click();

        pane.WaitForAssertion(() =>
        {
            var created = host.State.SelectedRow;
            Assert.NotNull(created);
            Assert.Null(created!.Id);
            Assert.Contains("+beta", created.PreviewTags);
        });
    }

    [Fact]
    public async Task A_new_entry_made_from_Without_plan_carries_no_plan()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var pane = RenderPlans(host);
        pane.Find("[data-testid='plan-rail-without-plan']").Click();
        pane.WaitForAssertion(() => Assert.True(host.State.WithoutPlanOnly));

        pane.Find("[data-testid='new-entry-button']").Click();

        pane.WaitForAssertion(() =>
        {
            var created = host.State.SelectedRow;
            Assert.NotNull(created);
            Assert.True(TasksDesktopState.IsUnplanned(created!));
        });
    }

    [Fact]
    public async Task Each_plan_carries_its_done_and_total_a_progress_line_and_its_run_state_as_coloured_text()
    {
        var (host, _) = await HostAsync();
        using var _host = host;

        var pane = RenderPlans(host);

        pane.WaitForAssertion(() =>
        {
            AngleSharp.Dom.IElement Plan(string name) => pane.Find($"[data-testid='plan-rail-plan'][data-plan='{name}']");
            string? State(string name) => Plan(name).QuerySelector("[data-testid='plan-rail-state']")?.TextContent;

            Assert.Equal("1/4", Text(Plan("alpha").QuerySelector("[data-testid='plan-rail-progress']")!));
            Assert.Equal("width: 25%", Plan("alpha").QuerySelector(".plan-rail__bar-fill")!.GetAttribute("style"));
            Assert.Null(State("alpha"));
            Assert.Equal("2 for you", Plan("alpha").QuerySelector("[data-testid='plan-rail-for-you']")!.TextContent);
            Assert.Equal("Queued 1st", State("beta"));
            Assert.Contains("plan-rail__state--queued", Plan("beta").QuerySelector("[data-testid='plan-rail-state']")!.ClassList);
            Assert.Equal("Blocked", State("delta"));
            Assert.Contains("plan-rail__state--blocked", Plan("delta").QuerySelector("[data-testid='plan-rail-state']")!.ClassList);
            Assert.Contains("plan-rail__bar--blocked", Plan("delta").QuerySelector(".plan-rail__bar")!.ClassList);
            Assert.Equal("Running", State("epsilon"));
            Assert.Contains("plan-rail__state--running", Plan("epsilon").QuerySelector("[data-testid='plan-rail-state']")!.ClassList);
            Assert.Equal("Draft", State("gamma"));
            Assert.Equal("alpha, 1 of 4 done, 2 for you", Plan("alpha").GetAttribute("aria-label"));
        });
    }

    [Fact]
    public async Task A_plan_with_nothing_to_say_shows_no_state()
    {
        var host = await TasksPaneHost.CreateAsync(Backlog);
        using var _host = host;
        await host.WriteEntryAsync("# Build it +quiet\n`prompt` `!in-progress`\n");
        await host.State.SelectAsync(null);

        var pane = RenderPlans(host);

        var plan = pane.Find("[data-testid='plan-rail-plan'][data-plan='quiet']");
        Assert.Null(plan.QuerySelector("[data-testid='plan-rail-state']"));
        Assert.Equal("0/1", Text(plan.QuerySelector("[data-testid='plan-rail-progress']")!));
        Assert.Equal("quiet, 0 of 1 done", plan.GetAttribute("aria-label"));
    }

    [Fact]
    public async Task Selecting_a_plan_lists_that_plan_and_selecting_it_again_lets_go()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var pane = RenderPlans(host);

        pane.Find("[data-testid='plan-rail-plan'][data-plan='alpha']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("true", pane.Find("[data-testid='plan-rail-plan'][data-plan='alpha']").GetAttribute("aria-pressed"));
            Assert.Equal("+alpha", host.State.SelectedPlan);
            Assert.All(host.State.FilteredRows, row => Assert.Contains("+alpha", row.PreviewTags));
            Assert.Equal(4, host.State.FilteredRows.Count);
        });

        pane.Find("[data-testid='plan-rail-plan'][data-plan='alpha']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Null(host.State.SelectedPlan);
            Assert.Equal("false", pane.Find("[data-testid='plan-rail-plan'][data-plan='alpha']").GetAttribute("aria-pressed"));
            Assert.Equal(host.State.ScopedRows.Count, host.State.FilteredRows.Count);
        });
    }

    [Fact]
    public async Task Now_across_plans_selects_its_list_and_lets_go_of_a_plan()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var pane = RenderPlans(host);

        pane.Find("[data-testid='plan-rail-plan'][data-plan='alpha']").Click();
        pane.Find("[data-testid='plan-rail-now']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.True(host.State.NowAcrossPlansOnly);
            Assert.Null(host.State.SelectedPlan);
            Assert.Equal(["Build it +alpha", "Run it +epsilon"], host.State.FilteredRows.Select(row => row.PreviewTitle).Order());
            Assert.Equal("true", pane.Find("[data-testid='plan-rail-now']").GetAttribute("aria-pressed"));
        });
    }

    [Fact]
    public async Task The_rail_keeps_every_plan_while_My_Day_is_on_and_a_plan_pressed_leaves_My_Day()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        // One +alpha entry in today's My Day: the other plans have nothing on it.
        await host.WriteEntryAsync($"# Review it +alpha\n`task` `!draft` `myday:{DateOnly.FromDateTime(DateTime.Now):yyyy-MM-dd}`\n");
        await host.State.SelectAsync(null);
        var pane = RenderPlans(host);

        IReadOnlyList<(string? Plan, string Progress)> Rail() =>
        [
            .. pane.FindAll("[data-testid='plan-rail-plan']")
                .Select(plan => (plan.GetAttribute("data-plan"), Text(plan.QuerySelector("[data-testid='plan-rail-progress']")!)))
        ];

        IReadOnlyList<(string? Plan, string Progress)> before = [];
        pane.WaitForAssertion(() =>
        {
            before = Rail();
            Assert.Equal(["alpha", "beta", "delta", "epsilon", "gamma"], before.Select(plan => plan.Plan));
        });
        var heading = Text(pane.Find("[data-testid='plan-rail-heading']"));

        pane.Find("[data-testid='flat-quick-view'][data-view='MyDay']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.NotNull(host.State.MyDayOn);
            Assert.Equal(before, Rail());
            Assert.Equal(heading, Text(pane.Find("[data-testid='plan-rail-heading']")));
        });

        pane.Find("[data-testid='plan-rail-plan'][data-plan='beta']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Null(host.State.MyDayOn);
            Assert.Equal("+beta", host.State.SelectedPlan);
            Assert.Equal("beta", pane.Find("[data-testid='plan-expanded']").GetAttribute("data-plan"));
        });
    }

    [Fact]
    public async Task My_Day_beside_the_rail_lets_go_of_a_plan_Now_or_Without_plan()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var pane = RenderPlans(host);

        // The rail opens on Now, across plans.
        pane.WaitForAssertion(() => Assert.True(host.State.NowAcrossPlansOnly));

        pane.Find("[data-testid='flat-quick-view'][data-view='MyDay']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.NotNull(host.State.MyDayOn);
            Assert.False(host.State.NowAcrossPlansOnly);
            Assert.Equal("false", pane.Find("[data-testid='plan-rail-now']").GetAttribute("aria-pressed"));
        });

        pane.Find("[data-testid='flat-quick-view'][data-view='Everything']").Click();
        pane.WaitForAssertion(() => Assert.Null(host.State.MyDayOn));

        pane.Find("[data-testid='plan-rail-plan'][data-plan='alpha']").Click();
        pane.WaitForAssertion(() => Assert.Equal("+alpha", host.State.SelectedPlan));

        pane.Find("[data-testid='flat-quick-view'][data-view='MyDay']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.NotNull(host.State.MyDayOn);
            Assert.Null(host.State.SelectedPlan);
        });

        pane.Find("[data-testid='flat-quick-view'][data-view='Everything']").Click();
        pane.Find("[data-testid='plan-rail-without-plan']").Click();
        pane.WaitForAssertion(() => Assert.True(host.State.WithoutPlanOnly));

        pane.Find("[data-testid='flat-quick-view'][data-view='MyDay']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.NotNull(host.State.MyDayOn);
            Assert.False(host.State.WithoutPlanOnly);
        });
    }

    [Fact]
    public async Task Now_across_plans_and_My_Day_keep_each_plans_done_and_total_whole()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        // One +alpha entry in today's My Day, so My Day narrows the rail to +alpha alone.
        await host.WriteEntryAsync($"# Review it +alpha\n`task` `!draft` `myday:{DateOnly.FromDateTime(DateTime.Now):yyyy-MM-dd}`\n");
        await host.State.SelectAsync(null);
        var pane = RenderPlans(host);

        AngleSharp.Dom.IElement Plan(string name) => pane.Find($"[data-testid='plan-rail-plan'][data-plan='{name}']");

        void AlphaReadsWhole()
        {
            Assert.Equal("1/5", Text(Plan("alpha").QuerySelector("[data-testid='plan-rail-progress']")!));
            Assert.Equal("width: 20%", Plan("alpha").QuerySelector(".plan-rail__bar-fill")!.GetAttribute("style"));
            Assert.Equal("alpha, 1 of 5 done, 2 for you", Plan("alpha").GetAttribute("aria-label"));
        }

        pane.WaitForAssertion(AlphaReadsWhole);

        // The rail opens on Now, across plans.
        pane.WaitForAssertion(() =>
        {
            Assert.True(host.State.NowAcrossPlansOnly);
            AlphaReadsWhole();
            Assert.Equal("0/1", Text(Plan("epsilon").QuerySelector("[data-testid='plan-rail-progress']")!));
        });

        pane.Find("[data-testid='flat-quick-view'][data-view='MyDay']").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.NotNull(host.State.MyDayOn);
            AlphaReadsWhole();
        });
    }

    [Fact]
    public async Task Beside_the_rail_the_tag_menu_keeps_people_and_tags_and_drops_the_plan_chips()
    {
        var (host, _) = await HostAsync();
        using var _host = host;

        var plans = RenderPlans(host);
        // Every entry: the menu offers the tags of what the rail item leaves in view.
        await plans.Find("[data-testid='plan-rail-now']").ClickAsync(new());
        await plans.Find("[data-testid='flat-tag-menu-button']").ClickAsync(new());
        var stripped = plans.FindAll("[data-testid='tag-filter-option']").Select(Text).ToList();

        Assert.True(stripped.Any(label => label.StartsWith("@bob", StringComparison.Ordinal)), string.Join(" | ", stripped));
        Assert.Contains(stripped, label => label.StartsWith("#docs", StringComparison.Ordinal));
        Assert.DoesNotContain(stripped, label => label.StartsWith('+'));
        Assert.DoesNotContain(stripped, label => label.StartsWith("No plan", StringComparison.Ordinal));

        var flat = host.Render();
        var all = flat.FindAll("[data-testid='tag-filter-option']").Select(Text).ToList();
        Assert.True(all.Any(label => label.StartsWith("+alpha", StringComparison.Ordinal)), string.Join(" | ", all));
    }

    /// <summary>The control kinds a bar draws, outside the session queue: each control's
    /// own base class, and whether it is a menu.</summary>
    private static IReadOnlySet<string> BarControlKinds(IRenderedComponent<TasksPane> pane) =>
        pane.FindAll(".filter-bar button")
            .Where(button => button.Closest(".filter-group--queue") is null
                && button.Closest(".filter-group--summary") is null
                && button.Closest(".popover-button__panel, [data-testid$='-panel']") is null)
            .Select(button => button.ClassList.Contains("flat-tab--menu") ? "flat-tab--menu" : button.ClassList.First())
            .ToHashSet();

    [Fact]
    public async Task Beside_the_rail_the_bar_draws_quiet_text_tabs_and_no_chips()
    {
        var (host, _) = await HostAsync();
        using var _host = host;

        var plans = RenderPlans(host);

        Assert.Equal(["flat-tab", "flat-tab--menu"], BarControlKinds(plans).Order());

        var stray = plans.FindAll(".filter-bar .chip")
            .Where(chip => chip.Closest(".filter-group--queue") is null
                && chip.Closest(".filter-group--summary") is null)
            .Select(chip => chip.OuterHtml)
            .ToList();
        Assert.True(stray.Count == 0, string.Join("\n", stray));
        Assert.Empty(plans.FindAll(".filter-bar svg.chip__icon"));
        Assert.Empty(plans.FindAll("[data-testid='tag-filter-row']"));
        Assert.Empty(plans.FindAll("[data-testid='myday-filter-option']"));
        foreach (var menu in new[] { "flat-type-menu", "flat-source-menu", "flat-tag-menu" })
        {
            Assert.NotEmpty(plans.FindAll($"[data-testid='{menu}-button']"));
        }

        // The quick views, then the two scopes that narrow what they leave, as glyphs with
        // counts; the word stays their name for a screen reader.
        Assert.Equal(
            ["Everything", "MyDay", "InTheQueue", "Waiting"],
            plans.FindAll("[data-testid='flat-quick-view']").Select(view => view.GetAttribute("data-view")));
        Assert.Equal(3, plans.FindAll("[data-testid='flat-quick-view'] svg.flat-tab__icon").Count);
        Assert.Equal(
            ["Ready in a plan", "Next actions"],
            plans.FindAll("[data-testid='plans-slices'] button .sr-only").Select(Text));
        Assert.Equal(
            ["All", "Draft", "Ready", "In progress", "Done"],
            plans.FindAll("[data-testid='flat-status-tab']").Select(Text));
    }

    [Fact]
    public async Task The_Board_lets_go_of_Now_across_plans_and_Without_plan()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var pane = RenderPlans(host);
        pane.WaitForAssertion(() => Assert.True(host.State.NowAcrossPlansOnly));

        pane.Render(parameters => parameters.Add(p => p.Layout, TasksLayout.Board));

        pane.WaitForAssertion(() =>
        {
            Assert.False(host.State.NowAcrossPlansOnly);
            Assert.False(host.State.WithoutPlanOnly);
        });
    }

    [Fact]
    public async Task On_a_narrow_column_the_rail_folds_into_the_Filter_menu()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var pane = RenderPlans(host);

        await pane.InvokeAsync(() => pane.Instance.ListNarrowChangedAsync(true));

        Assert.DoesNotContain("backlog-list--plans", pane.Find(".backlog-list").ClassList);
        Assert.Empty(pane.FindAll("[data-testid='plan-rail']"));
        var trigger = pane.Find("[data-testid='filter-menu-button']");
        // Now, across plans is selected from the start.
        Assert.Equal("Pick a plan — 1 filter on", trigger.GetAttribute("title"));

        await trigger.ClickAsync(new());

        var rail = Assert.Single(pane.FindAll("[data-testid='plan-rail']"));
        Assert.NotNull(rail.Closest("[data-testid='filter-menu-panel']"));

        await rail.QuerySelector("[data-testid='plan-rail-plan'][data-plan='alpha']")!.ClickAsync(new());

        Assert.Equal("+alpha", host.State.SelectedPlan);
        Assert.Equal("Pick a plan — 1 filter on", pane.Find("[data-testid='filter-menu-button']").GetAttribute("title"));
    }

    [Fact]
    public async Task A_blocked_plan_names_the_open_impediment_holding_it_back_in_its_tooltip()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var asked = new List<(string Plan, IReadOnlyCollection<Guid> Entries)>();
        var source = new PlanImpedimentReader((plan, entries) =>
        {
            asked.Add((plan, entries));
            return plan == "delta" ? "Roofer not booked" : null;
        });

        host.Context.Services.AddSingleton(source);

        var pane = host.Context.Render<TasksPane>(parameters => parameters
            .Add(p => p.GroupsByPlan, true));

        pane.WaitForAssertion(() =>
        {
            var delta = pane.Find("[data-testid='plan-rail-plan'][data-plan='delta']");
            var state = delta.QuerySelector("[data-testid='plan-rail-state']")!;
            Assert.Equal("Blocked", Text(state));
            Assert.Equal("Blocked · Roofer not booked", state.GetAttribute("title"));
            Assert.Equal("delta, 0 of 1 done, Blocked · Roofer not booked", delta.GetAttribute("aria-label"));
        });

        // Asked only for the Blocked plan, with its open entry's id and the bare tag.
        var (plan, entries) = Assert.Single(asked.DistinctBy(call => call.Plan));
        Assert.Equal("delta", plan);
        var roof = host.State.Rows.Single(row => row.PreviewTitle.StartsWith("Fix the roof", StringComparison.Ordinal));
        Assert.Equal([roof.Id!.Value], entries);
    }

    [Fact]
    public async Task A_blocked_plan_with_no_impediment_linked_reads_plain_Blocked()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        var source = new PlanImpedimentReader((_, _) => null);

        host.Context.Services.AddSingleton(source);

        var pane = host.Context.Render<TasksPane>(parameters => parameters
            .Add(p => p.GroupsByPlan, true));

        pane.WaitForAssertion(() =>
        {
            var delta = pane.Find("[data-testid='plan-rail-plan'][data-plan='delta']");
            Assert.Equal("Blocked", delta.QuerySelector("[data-testid='plan-rail-state']")!.GetAttribute("title"));
            Assert.Equal("delta, 0 of 1 done, Blocked", delta.GetAttribute("aria-label"));
            // A state that is not Blocked carries no tooltip.
            Assert.Null(pane.Find("[data-testid='plan-rail-plan'][data-plan='gamma'] [data-testid='plan-rail-state']").GetAttribute("title"));
        });
    }

    [Fact]
    public async Task The_rail_names_an_impediment_once_the_source_says_it_changed()
    {
        var (host, _) = await HostAsync();
        using var _host = host;
        string? title = null;
        Action? changed = null;
        var source = new PlanImpedimentReader(
            (_, _) => title,
            watch: callback =>
            {
                changed = callback;
                return new Released(() => changed = null);
            });

        host.Context.Services.AddSingleton(source);

        var pane = host.Context.Render<TasksPane>(parameters => parameters
            .Add(p => p.GroupsByPlan, true));
        string? Tooltip() => pane.Find("[data-testid='plan-rail-plan'][data-plan='delta'] [data-testid='plan-rail-state']").GetAttribute("title");

        pane.WaitForAssertion(() => Assert.Equal("Blocked", Tooltip()));

        title = "Roofer not booked";
        Assert.NotNull(changed);
        changed!();

        pane.WaitForAssertion(() => Assert.Equal("Blocked · Roofer not booked", Tooltip()));
    }

    private sealed class Released(Action release) : IDisposable
    {
        public void Dispose() => release();
    }

    [Theory]
    [InlineData(1, "1st")]
    [InlineData(2, "2nd")]
    [InlineData(3, "3rd")]
    [InlineData(4, "4th")]
    [InlineData(11, "11th")]
    [InlineData(12, "12th")]
    [InlineData(13, "13th")]
    [InlineData(21, "21st")]
    [InlineData(22, "22nd")]
    public void A_queue_place_reads_as_an_ordinal(int place, string expected) =>
        Assert.Equal(expected, PlanRail.Ordinal(place));
}
