using System.Globalization;

using Backlog.Modules.Work.UI.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UI.UnitTests;

/// <summary>
/// The controls above the Tasks list beside the plan rail, which were the retired Flat
/// view's, and the rail's Without plan (local ADR 0072 §2, §3;
/// <c>.devbook/domain/work/requirements.task.md#plans-view</c>): the open entries in no plan,
/// under quiet text tabs, and Select → new plan with its one line of text actions while
/// rows are picked.
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class FlatListTests
{
    private const string Backlog = "JSdotNet/Backlog";
    private const string BacklogClone = @"D:\Repos\Backlog";

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private static string Token(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed record Seeded(
        TasksPaneHost Host,
        TasksSessionRequestTests.FakeEntrySessionRequests Queue,
        EntryRow Runbook,
        EntryRow Certificate,
        EntryRow Prompt,
        EntryRow PlanEntry,
        EntryRow PlanEntryOnMyDay,
        EntryRow Done);

    private static async Task<Seeded> SeedAsync()
    {
        var host = await TasksPaneHost.CreateAsync(Backlog);
        host.GitHub.Settings.SetCloneDirectory("backlog", BacklogClone);

        var runbook = await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `#ops`\n");
        var certificate = await host.WriteEntryAsync($"# Renew the certificate\n`task` `!draft` `myday:{Token(Today)}`\n");
        var prompt = await host.WriteEntryAsync($"# Add the export\n`prompt` `!ready` `repo:{Backlog}`\n");
        var planEntry = await host.WriteEntryAsync("# 14 - Issue device-bound tokens +zta\n`prompt` `!ready`\n");
        var planEntryOnMyDay = await host.WriteEntryAsync($"# 16 - Keep sessions alive +zta\n`prompt` `!in-progress` `myday:{Token(Today)}`\n");
        var done = await host.WriteEntryAsync($"# Filed it\n`task` `!done` `completed:{Token(Today.AddDays(-3))}`\n");
        await host.State.SelectAsync(null);

        var queue = new TasksSessionRequestTests.FakeEntrySessionRequests();
        host.Context.Services.AddSingleton<IEntrySessionRequests>(queue);
        host.Context.Services.AddSingleton<ISessionQueueOrder>(queue.Order);
        // The pane's today must be the local date Today stamps; a FakeTimeProvider reads
        // local time in UTC unless told otherwise, which splits them around midnight.
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        clock.SetLocalTimeZone(TimeZoneInfo.Local);
        host.Context.Services.AddSingleton<TimeProvider>(clock);

        return new Seeded(host, queue, runbook, certificate, prompt, planEntry, planEntryOnMyDay, done);
    }

    private static IRenderedComponent<TasksPane> RenderRail(TasksPaneHost host) =>
        host.Context.Render<TasksPane>(parameters => parameters.Add(pane => pane.GroupsByPlan, true));

    /// <summary>The rail with Without plan selected: the open entries in no plan.</summary>
    private static IRenderedComponent<TasksPane> RenderWithoutPlan(TasksPaneHost host)
    {
        var pane = RenderRail(host);
        pane.Find("[data-testid='plan-rail-without-plan']").Click();
        pane.WaitForAssertion(() => Assert.True(host.State.WithoutPlanOnly));
        return pane;
    }

    /// <summary>The rail with no item selected: every entry the bar lets through.</summary>
    private static IRenderedComponent<TasksPane> RenderEverything(TasksPaneHost host)
    {
        var pane = RenderRail(host);
        pane.Find("[data-testid='plan-rail-now']").Click();
        pane.WaitForAssertion(() => Assert.False(host.State.NowAcrossPlansOnly));
        return pane;
    }

    private static string RowTestId(EntryRow row) => $"entry-list-{row.TaskId}";

    private static IReadOnlyList<string> Titles(IRenderedComponent<TasksPane> pane) =>
        [.. pane.FindAll("[data-testid='entry-list'] .task-item__title").Select(title => title.TextContent.Trim())];

    /// <summary>Ticks a row's box, pressing Select → new plan first when the boxes are not
    /// drawn yet: the boxes are the selection mode's, as in every other view.</summary>
    private static async Task TickAsync(IRenderedComponent<TasksPane> pane, EntryRow row)
    {
        var box = $"[data-testid='{RowTestId(row)}-select'] input";
        if (pane.FindAll(box).Count == 0)
        {
            await pane.Find("[data-testid='flat-select-new-plan']").ClickAsync(new());
        }

        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll(box)));
        await pane.Find(box).ClickAsync(new());
    }

    private static string Text(AngleSharp.Dom.IElement element) => element.TextContent.Trim();

    // --- What Without plan lists ------------------------------------------------

    [Fact]
    public async Task Without_plan_lists_the_open_unplanned_entries_and_no_plan_entry_even_on_My_Day()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderWithoutPlan(host);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["Add the export", "Renew the certificate", "Write the runbook"], Titles(pane).Order());
            Assert.Equal("3", Text(pane.Find("[data-testid='plan-rail-without-plan'] [data-testid='plan-rail-count']")));
        });
    }

    [Fact]
    public async Task A_plan_entry_on_My_Day_is_reached_through_My_Day()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderWithoutPlan(host);
        pane.WaitForAssertion(() => Assert.DoesNotContain("16 - Keep sessions alive +zta", Titles(pane)));

        await pane.Find("[data-testid='flat-quick-view'][data-view='MyDay']").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.False(host.State.WithoutPlanOnly);
            Assert.Equal(["16 - Keep sessions alive +zta", "Renew the certificate"], Titles(pane).Order());
        });
    }

    [Fact]
    public async Task A_pane_that_offers_no_rail_still_lists_every_entry_under_the_chip_bar()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = host.Render();

        pane.WaitForAssertion(() => Assert.Contains("14 - Issue device-bound tokens +zta", Titles(pane)));
        Assert.NotEmpty(pane.FindAll("[data-testid='myday-filter-option']"));
        Assert.Empty(pane.FindAll("[data-testid='flat-quick-views']"));
        Assert.Empty(pane.FindAll("[data-testid='plan-rail']"));
    }

    // --- The quiet bar --------------------------------------------------------

    [Fact]
    public async Task The_bar_draws_quiet_tabs_in_place_of_the_chip_rows()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderEverything(host);

        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='flat-quick-view']")));

        Assert.Equal(
            // Everything counts the open rows, as My Day does: the three unplanned open
            // entries and the two plan entries.
            ["Everything 5", "My Day 2", "In the queue 0", "Waiting 0"],
            pane.FindAll("[data-testid='flat-quick-view']").Select(tab => string.Join(' ', Text(tab).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));
        Assert.Equal("true", pane.Find("[data-testid='flat-quick-view'][data-view='Everything']").GetAttribute("aria-checked"));
        Assert.Equal(["All", "Draft", "Ready", "In progress", "Done"], pane.FindAll("[data-testid='flat-status-tab']").Select(Text));
        Assert.Equal("true", pane.Find("[data-testid='flat-status-tab'][data-status='']").GetAttribute("aria-checked"));
        Assert.NotNull(pane.Find("[data-testid='flat-type-menu']"));
        Assert.NotNull(pane.Find("[data-testid='flat-source-menu']"));
        Assert.NotNull(pane.Find("[data-testid='flat-tag-menu']"));
        Assert.Equal("Sort: status", Text(pane.Find("[data-testid='sort-by-status']")));

        // The chip rows are gone: no scope chips, no status chips, no tag strip.
        Assert.Empty(pane.FindAll("[data-testid='myday-filter-option']"));
        Assert.Empty(pane.FindAll("[data-testid='status-filter-option']"));
        Assert.Empty(pane.FindAll("[data-testid='tag-filter-row']"));

        Assert.Equal("Select", Text(pane.Find("[data-testid='bulk-select-toggle']")));
        Assert.Equal("Select → new plan", Text(pane.Find("[data-testid='flat-select-new-plan']")));
    }

    [Fact]
    public async Task Rows_draw_no_box_until_Select_is_pressed()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderWithoutPlan(host);
        pane.WaitForAssertion(() => Assert.Contains("Write the runbook", Titles(pane)));

        Assert.Empty(pane.FindAll($"[data-testid='{RowTestId(seeded.Runbook)}-select']"));

        await pane.Find("[data-testid='bulk-select-toggle']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll($"[data-testid='{RowTestId(seeded.Runbook)}-select'] input")));
        Assert.True(host.State.SelectionMode);

        await pane.Find("[data-testid='bulk-select-toggle']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll($"[data-testid='{RowTestId(seeded.Runbook)}-select']")));
    }

    [Fact]
    public async Task My_Day_narrows_the_list_to_todays_entries_and_Everything_widens_it_again()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderEverything(host);
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("[data-testid='flat-quick-view']")));

        await pane.Find("[data-testid='flat-quick-view'][data-view='MyDay']").ClickAsync(new());

        pane.WaitForAssertion(() =>
            Assert.Equal(["16 - Keep sessions alive +zta", "Renew the certificate"], Titles(pane).Order()));
        Assert.Equal("true", pane.Find("[data-testid='flat-quick-view'][data-view='MyDay']").GetAttribute("aria-checked"));

        await pane.Find("[data-testid='flat-quick-view'][data-view='Everything']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Contains("Write the runbook", Titles(pane)));
        Assert.Null(host.State.MyDayOn);
    }

    [Fact]
    public async Task The_status_tabs_open_on_All_and_Done_lists_the_finished_ones()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderEverything(host);
        pane.WaitForAssertion(() => Assert.Contains("Filed it", host.State.FilteredRows.Select(row => row.PreviewTitle)));

        await pane.Find("[data-testid='flat-status-tab'][data-status='done']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Equal(["Filed it"], host.State.FilteredRows.Select(row => row.PreviewTitle)));
    }

    [Fact]
    public async Task A_filter_narrows_the_selected_plan_and_the_plan_stays_selected()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;
        await host.WriteEntryAsync("# 15 - Write the audit note +zta\n`task` `!ready`\n");
        await host.State.SelectAsync(null);

        var pane = RenderRail(host);
        pane.Find("[data-testid='plan-rail-plan'][data-plan='zta']").Click();
        pane.WaitForAssertion(() => Assert.Equal("+zta", host.State.SelectedPlan));

        host.State.SetTypeFilter(EntryType.Prompt);

        pane.WaitForAssertion(() =>
        {
            Assert.Equal("+zta", host.State.SelectedPlan);
            Assert.All(host.State.FilteredRows, row => Assert.Equal(EntryType.Prompt, row.PreviewType));
            Assert.DoesNotContain("15 - Write the audit note +zta", host.State.FilteredRows.Select(row => row.PreviewTitle));
        });
    }

    // --- Selection ------------------------------------------------------------

    [Fact]
    public async Task Select_puts_up_the_selection_bar_with_select_all_and_the_bulk_groups()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderWithoutPlan(host);
        pane.WaitForAssertion(() => Assert.Contains("Write the runbook", Titles(pane)));
        Assert.Empty(pane.FindAll("[data-testid='bulk-bar']"));

        await pane.Find("[data-testid='bulk-select-toggle']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Equal("0 tasks selected", Text(pane.Find("[data-testid='bulk-bar-count']"))));
        Assert.NotNull(pane.Find("[data-testid='bulk-bar-select-all'] input"));

        await pane.Find($"[data-testid='{RowTestId(seeded.Runbook)}-select'] input").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='bulk-actions']")));
        Assert.Empty(pane.FindAll("[data-testid='flat-selection']"));
    }

    [Fact]
    public async Task Select_new_plan_shows_one_line_of_text_actions_for_the_picked_rows()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderWithoutPlan(host);
        pane.WaitForAssertion(() => Assert.Contains("Write the runbook", Titles(pane)));
        Assert.Empty(pane.FindAll("[data-testid='flat-selection']"));

        await TickAsync(pane, seeded.Runbook);

        pane.WaitForAssertion(() =>
        {
            var bar = pane.Find("[data-testid='bulk-bar']");
            Assert.Equal("1 task selected", Text(bar.QuerySelector("[data-testid='bulk-bar-count']")!));
            var line = bar.QuerySelector("[data-testid='flat-selection']")!;
            Assert.NotNull(line.QuerySelector("[data-testid='flat-make-plan']"));
            Assert.NotNull(line.QuerySelector("[data-testid='flat-add-to-plan']"));
            Assert.NotNull(line.QuerySelector("[data-testid='flat-queue-each']"));
            Assert.NotNull(line.QuerySelector("[data-testid='flat-selection-status']"));
        });

        // The plan-making acts, not the bulk groups.
        Assert.Empty(pane.FindAll("[data-testid='bulk-actions']"));
    }

    [Fact]
    public async Task Select_new_plan_is_offered_with_a_plan_selected()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderRail(host);
        pane.Find("[data-testid='plan-rail-plan'][data-plan='zta']").Click();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='plan-expanded']")));

        await pane.Find("[data-testid='flat-select-new-plan']").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.True(host.State.SelectionMode);
            Assert.Empty(pane.FindAll("[data-testid='flat-select-new-plan']"));
        });
    }

    [Fact]
    public async Task Delete_closes_the_plan_views_selection_line_and_takes_the_picked_rows()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderRail(host);
        pane.Find("[data-testid='plan-rail-plan'][data-plan='zta']").Click();
        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='plan-expanded']")));
        await pane.Find("[data-testid='flat-select-new-plan']").ClickAsync(new());

        foreach (var row in new[] { seeded.PlanEntry, seeded.PlanEntryOnMyDay })
        {
            var box = pane.FindAll("[data-testid='plan-section-row']")
                .Select(wrap => wrap.QuerySelector($"[data-task-id='{row.TaskId}']") is null ? null : wrap.QuerySelector("[data-testid='plan-section-row-select'] input"))
                .FirstOrDefault(found => found is not null);
            Assert.NotNull(box);
            await box.ChangeAsync(new() { Value = true });
        }

        pane.WaitForAssertion(() =>
        {
            var line = pane.Find("[data-testid='flat-selection']");
            var delete = Assert.Single(line.QuerySelectorAll("[data-testid='bulk-delete']"));
            Assert.Same(delete, line.Children[^1]);
            Assert.Contains("Delete 2 tasks", delete.TextContent, StringComparison.Ordinal);
            Assert.Contains("btn--danger", delete.ClassName, StringComparison.Ordinal);
        });

        await pane.Find("[data-testid='flat-selection'] [data-testid='bulk-delete']").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.DoesNotContain(host.State.Rows, row => row.TaskId == seeded.PlanEntry.TaskId || row.TaskId == seeded.PlanEntryOnMyDay.TaskId);
            Assert.Contains(host.State.Rows, row => row.TaskId == seeded.Runbook.TaskId);
            Assert.Equal(0, host.State.SelectionCount);
        });
    }

    [Fact]
    public async Task Clear_lets_go_of_the_selection_and_the_line_goes()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderWithoutPlan(host);
        pane.WaitForAssertion(() => Assert.Contains("Write the runbook", Titles(pane)));
        await TickAsync(pane, seeded.Runbook);
        pane.WaitForAssertion(() => pane.Find("[data-testid='flat-selection']"));

        await pane.Find("[data-testid='bulk-bar-clear']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("[data-testid='bulk-bar']")));
        Assert.Empty(pane.FindAll("[data-testid='flat-selection']"));
        Assert.Equal(0, host.State.SelectionCount);
        Assert.False(host.State.SelectionMode);
    }

    [Fact]
    public async Task Status_sets_one_status_across_the_picked_rows()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderWithoutPlan(host);
        pane.WaitForAssertion(() => Assert.Contains("Write the runbook", Titles(pane)));
        await TickAsync(pane, seeded.Runbook);
        await TickAsync(pane, seeded.Certificate);

        await pane.Find("[data-testid='flat-selection-status'] button").ClickAsync(new());
        await pane.Find("[data-testid='flat-selection-status-option'][data-status='InProgress']").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(EntryStatus.InProgress, seeded.Runbook.PreviewStatus);
            Assert.Equal(EntryStatus.InProgress, seeded.Certificate.PreviewStatus);
        });
        Assert.Equal(EntryStatus.Ready, seeded.Prompt.PreviewStatus);
    }

    [Fact]
    public async Task Add_to_plan_files_the_picked_rows_under_the_plan_and_they_leave_Without_plan()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderWithoutPlan(host);
        pane.WaitForAssertion(() => Assert.Contains("Write the runbook", Titles(pane)));
        await TickAsync(pane, seeded.Runbook);

        await pane.Find("[data-testid='flat-add-to-plan'] button").ClickAsync(new());
        await pane.Find("[data-testid='flat-add-to-plan-option'][data-plan='+zta']").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.Contains("+zta", seeded.Runbook.PreviewTags);
            Assert.DoesNotContain("Write the runbook", Titles(pane));
        });
        Assert.Contains("ops", seeded.Runbook.PreviewTags);
    }

    [Fact]
    public async Task Make_a_plan_files_the_picked_rows_under_a_new_plan_the_rail_then_lists()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderWithoutPlan(host);
        pane.WaitForAssertion(() => Assert.Contains("Write the runbook", Titles(pane)));
        await TickAsync(pane, seeded.Runbook);
        await TickAsync(pane, seeded.Certificate);

        await pane.Find("[data-testid='flat-make-plan'] button").ClickAsync(new());
        Assert.True(pane.Find("[data-testid='flat-make-plan-submit']").HasAttribute("disabled"));
        await pane.Find("[data-testid='flat-make-plan-name'] input").InputAsync(new() { Value = "Ops hygiene" });
        await pane.Find("[data-testid='flat-make-plan-submit']").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.Contains("+ops-hygiene", seeded.Runbook.PreviewTags);
            Assert.Contains("+ops-hygiene", seeded.Certificate.PreviewTags);
            Assert.DoesNotContain("Write the runbook", Titles(pane));
            Assert.DoesNotContain("Renew the certificate", Titles(pane));
            Assert.NotNull(pane.Find("[data-testid='plan-rail-plan'][data-plan='ops-hygiene']"));
        });
    }

    [Fact]
    public async Task Queue_each_asks_for_a_session_per_picked_prompt_and_passes_over_the_rest()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderWithoutPlan(host);
        pane.WaitForAssertion(() => Assert.Contains("Add the export", Titles(pane)));

        // A task is not a prompt: alone, nothing can be queued.
        await TickAsync(pane, seeded.Runbook);
        pane.WaitForAssertion(() => Assert.True(pane.Find("[data-testid='flat-queue-each']").HasAttribute("disabled")));

        await TickAsync(pane, seeded.Prompt);
        pane.WaitForAssertion(() => Assert.False(pane.Find("[data-testid='flat-queue-each']").HasAttribute("disabled")));

        await pane.Find("[data-testid='flat-queue-each']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Equal((seeded.Prompt.Id!.Value, Backlog, BacklogClone), Assert.Single(seeded.Queue.Asked)));
    }

    [Fact]
    public async Task A_plan_entry_is_never_queued_on_its_own_by_Queue_each()
    {
        var seeded = await SeedAsync();
        using var host = seeded.Host;

        var pane = RenderEverything(host);
        pane.WaitForAssertion(() => Assert.Contains("16 - Keep sessions alive +zta", Titles(pane)));

        await TickAsync(pane, seeded.PlanEntryOnMyDay);
        await TickAsync(pane, seeded.Prompt);
        pane.WaitForAssertion(() => Assert.False(pane.Find("[data-testid='flat-queue-each']").HasAttribute("disabled")));

        await pane.Find("[data-testid='flat-queue-each']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Equal(seeded.Prompt.Id!.Value, Assert.Single(seeded.Queue.Asked).EntryId));
    }

    // --- The state's rule -----------------------------------------------------

    [Theory]
    [InlineData("zta", "+zta")]
    [InlineData("  ", null)]
    [InlineData("Ops hygiene", "+ops-hygiene")]
    [InlineData("+Zero trust  auth", "+zero-trust-auth")]
    public void A_typed_plan_name_becomes_one_plan_tag(string typed, string? expected) =>
        Assert.Equal(expected, TasksPane.PlanTagFor(typed));
}
