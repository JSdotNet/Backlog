using AngleSharp.Dom;

using Backlog.Modules.Work.UI.Tasks;

using Bunit;

using Microsoft.AspNetCore.Components.Web;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// The person's arrangement of the plan rail — the order of the plans and which are for
/// later — and what each plan says waits on the person or can be queued.
/// </summary>
/// <remarks>Rule: .devbook/domain/work/requirements.task.md#requirement-the-person-orders-the-plans-on-the-rail</remarks>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class PlanArrangementTests
{
    private static readonly IReadOnlyList<PlanRailPlan> Plans = [Plan("a"), Plan("b"), Plan("c"), Plan("d")];

    private static PlanRailPlan Plan(string name) => new("+" + name, name, 0, 1, PlanRunState.None, 0, 0);

    /// <summary>The rail top to bottom, a bar before the plans for later.</summary>
    private static string Drawn(PlanArrangement arrangement, IReadOnlyList<PlanRailPlan>? plans = null)
    {
        var (active, later) = arrangement.Arrange(plans ?? Plans);

        return string.Concat(active.Select(plan => plan.Name)) + "|" + string.Concat(later.Select(plan => plan.Name));
    }

    [Theory]
    [InlineData("+a", "+c", "bcad|")]
    [InlineData("+d", "+b", "adbc|")]
    [InlineData("+b", "+b", "abcd|")]
    [InlineData("+b", "+gone", "abcd|")]
    public void A_moved_plan_takes_the_place_of_the_one_it_is_put_on(string tag, string target, string expected) =>
        Assert.Equal(expected, Drawn(PlanArrangement.None.Place(Plans, tag, target)));

    [Fact]
    public void A_plan_for_later_is_listed_last_and_returns_to_its_place_when_brought_back()
    {
        var moved = PlanArrangement.None.Place(Plans, "+d", "+a");

        var parked = moved.WithLater("+d", true);

        Assert.Equal("dabc|", Drawn(moved));
        Assert.Equal("abc|d", Drawn(parked));
        Assert.Equal("dabc|", Drawn(parked.WithLater("+d", false)));
    }

    [Fact]
    public void A_plan_put_on_one_of_the_other_group_joins_that_group()
    {
        var parked = PlanArrangement.None.WithLater("+c", true).WithLater("+a", true);
        Assert.Equal("bd|ac", Drawn(parked));

        Assert.Equal("d|abc", Drawn(parked.Place(Plans, "+b", "+a")));
        Assert.Equal("cbd|a", Drawn(parked.Place(Plans, "+c", "+b")));
        Assert.Equal("b|dac", Drawn(parked.PlaceFirstForLater(Plans, "+d")));
        Assert.Equal("abc|d", Drawn(PlanArrangement.None.PlaceFirstForLater(Plans, "+d")));
    }

    [Fact]
    public void A_plan_out_of_view_keeps_its_place_and_a_new_plan_follows_the_placed_ones()
    {
        var arranged = PlanArrangement.None.Place(Plans, "+d", "+a");

        // b is out of the repository scope while a move is made.
        var narrowed = arranged.Place([Plan("a"), Plan("c"), Plan("d")], "+c", "+d");

        Assert.Equal("cdab|", Drawn(narrowed));
        Assert.Equal("cdab0|", Drawn(narrowed, [Plan("0"), .. Plans]));
    }

    // --- On the rail -------------------------------------------------------------

    private static async Task<(TasksPaneHost Host, IRenderedComponent<TasksPane> Pane, List<PlanArrangement> Kept)> RenderAsync(params string[] entries)
    {
        var host = await TasksPaneHost.CreateAsync("JSdotNet/Backlog");
        foreach (var entry in entries) await host.WriteEntryAsync(entry);
        await host.State.SelectAsync(null);

        var kept = new List<PlanArrangement>();
        var pane = host.Context.Render<TasksPane>(parameters => parameters
            .Add(pane => pane.GroupsByPlan, true)
            .Add(pane => pane.PlanArrangementChanged, kept.Add));

        return (host, pane, kept);
    }

    private static readonly string[] ThreePlans =
    [
        "# One +alpha\n`prompt` `!ready`\n",
        "# Two +beta\n`prompt` `!ready`\n",
        "# Three +gamma\n`prompt` `!ready`\n",
    ];

    /// <summary>The rail's plans and Later heading, top to bottom.</summary>
    private static IEnumerable<string?> Listed(IRenderedComponent<TasksPane> pane) =>
        pane.FindAll("[data-testid='plan-rail-plan'], [data-testid='plan-rail-later']")
            .Select(item => item.GetAttribute("data-plan") ?? item.TextContent.Trim());

    private static IElement Row(IRenderedComponent<TasksPane> pane, string plan) =>
        pane.Find($"[data-testid='plan-rail-plan'][data-plan='{plan}']");

    private static void Choose(IRenderedComponent<TasksPane> pane, string plan, string label)
    {
        Row(pane, plan).ParentElement!.ContextMenu();
        pane.FindAll("[role='menuitem']").Single(button => button.TextContent.Trim() == label).Click();
    }

    [Fact]
    public async Task Moving_a_plan_from_the_keyboard()
    {
        var (host, pane, kept) = await RenderAsync(ThreePlans);
        using var _ = host;

        Row(pane, "gamma").KeyDown(new KeyboardEventArgs { Key = "ArrowUp", AltKey = true });

        Assert.Equal(["alpha", "gamma", "beta"], Listed(pane));
        Assert.Equal(["alpha", "gamma", "beta"], Assert.Single(kept).Order);

        // The first plan has nowhere further up to go.
        Row(pane, "alpha").KeyDown(new KeyboardEventArgs { Key = "ArrowUp", AltKey = true });
        Assert.Single(kept);
    }

    [Fact]
    public async Task Marking_a_plan_for_later()
    {
        var (host, pane, _) = await RenderAsync(ThreePlans);
        using var _host = host;

        Choose(pane, "alpha", "Do later");

        Assert.Equal(["beta", "gamma", "Later · 1", "alpha"], Listed(pane));
        Assert.Equal("Plans · 2", pane.Find("[data-testid='plan-rail-heading']").TextContent.Trim());
    }

    [Fact]
    public async Task Bringing_a_plan_back()
    {
        var (host, pane, _) = await RenderAsync(ThreePlans);
        using var _host = host;
        Choose(pane, "alpha", "Do later");

        Choose(pane, "alpha", "Bring back from later");

        Assert.Equal(["alpha", "beta", "gamma"], Listed(pane));
    }

    [Fact]
    public async Task Dragging_a_plan_shows_where_it_lands_and_keeps_it_only_on_a_drop()
    {
        var (host, pane, kept) = await RenderAsync(ThreePlans);
        using var _ = host;
        var rail = pane.FindComponent<PlanRailPlans>();

        await rail.InvokeAsync(() => rail.Instance.PointerDragStart("+alpha"));
        Assert.Equal(["alpha", "beta", "gamma", "Later · 0"], Listed(pane));

        await rail.InvokeAsync(() => rail.Instance.PointerDragOver("+gamma"));
        Assert.Equal(["beta", "gamma", "alpha", "Later · 0"], Listed(pane));

        await rail.InvokeAsync(rail.Instance.PointerDragCancel);
        Assert.Equal(["alpha", "beta", "gamma"], Listed(pane));
        Assert.Empty(kept);

        await rail.InvokeAsync(() => rail.Instance.PointerDragStart("+alpha"));
        await rail.InvokeAsync(() => rail.Instance.PointerDragOver(PlanRailPlans.LaterHeadingId));
        await rail.InvokeAsync(rail.Instance.PointerDragEnd);
        Assert.Equal(["beta", "gamma", "Later · 1", "alpha"], Listed(pane));
        Assert.Equal(["alpha"], Assert.Single(kept).Later);
    }

    [Fact]
    public async Task A_drag_over_the_later_heading_crosses_it_and_going_back_undoes_the_step()
    {
        var (host, pane, kept) = await RenderAsync(ThreePlans);
        using var _ = host;
        var rail = pane.FindComponent<PlanRailPlans>();
        Task Over(string? id) => rail.InvokeAsync(() => rail.Instance.PointerDragOver(id));
        Choose(pane, "gamma", "Do later");
        kept.Clear();

        await rail.InvokeAsync(() => rail.Instance.PointerDragStart("+gamma"));
        await Over(PlanRailPlans.LaterHeadingId);
        Assert.Equal(["alpha", "beta", "gamma", "Later · 0"], Listed(pane));

        await Over("+gamma");
        await Over(PlanRailPlans.LaterHeadingId);
        Assert.Equal(["alpha", "beta", "Later · 1", "gamma"], Listed(pane));

        // Dropped where it started: nothing to keep.
        await rail.InvokeAsync(rail.Instance.PointerDragEnd);
        Assert.Empty(kept);

        await rail.InvokeAsync(() => rail.Instance.PointerDragStart("+gamma"));
        await Over(PlanRailPlans.LaterHeadingId);
        await rail.InvokeAsync(rail.Instance.PointerDragEnd);
        Assert.Equal(["alpha", "beta", "gamma"], Listed(pane));
        Assert.Empty(Assert.Single(kept).Later);
    }

    [Fact]
    public async Task Moving_a_plan_to_the_bottom_and_top_from_its_menu()
    {
        var (host, pane, _) = await RenderAsync(ThreePlans);
        using var _host = host;

        Choose(pane, "alpha", "Move to bottom");
        Assert.Equal(["beta", "gamma", "alpha"], Listed(pane));

        Choose(pane, "alpha", "Move to top");
        Assert.Equal(["alpha", "beta", "gamma"], Listed(pane));
    }

    [Fact]
    public async Task A_menu_closed_by_Escape_gives_the_focus_back_to_its_plan()
    {
        var (host, pane, kept) = await RenderAsync(ThreePlans);
        using var _ = host;
        Row(pane, "beta").ParentElement!.ContextMenu();
        var before = host.Context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"].Count;

        pane.Find("[role='menuitem']").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(pane.FindAll("[role='menuitem']"));
        Assert.True(host.Context.JSInterop.Invocations["Blazor._internal.domWrapper.focus"].Count > before);
        Assert.Empty(kept);
    }

    [Fact]
    public async Task A_manual_task_and_a_ready_prompt()
    {
        var (host, pane, _) = await RenderAsync(
            "# One +alpha\n`task` `!ready`\n", "# Two +alpha\n`prompt` `!ready`\n", "# Three +alpha\n`prompt` `!ready`\n");
        using var _host = host;

        Assert.Equal("1 for you", Row(pane, "alpha").QuerySelector("[data-testid='plan-rail-for-you']")?.TextContent);
        Assert.Equal("2 to queue", Row(pane, "alpha").QuerySelector("[data-testid='plan-rail-to-queue']")?.TextContent);
    }

    [Fact]
    public async Task Work_the_person_cannot_do_yet()
    {
        var (host, pane, _) = await RenderAsync("# One +alpha\n`task` `!draft`\n");
        using var _host = host;

        Assert.Null(Row(pane, "alpha").QuerySelector("[data-testid='plan-rail-for-you'], [data-testid='plan-rail-to-queue']"));
    }

    [Fact]
    public async Task Selecting_a_plan()
    {
        var (host, pane, _) = await RenderAsync(ThreePlans);
        using var _host = host;

        Row(pane, "gamma").Click();

        Assert.Equal("+gamma", host.State.SelectedPlan);
        Assert.Equal(["alpha", "beta", "gamma"], Listed(pane));
    }

    [Theory]
    // The person's own: a task or test ready or begun, and an entry held for them.
    [InlineData("`task` `!ready`", "1 for you", null)]
    [InlineData("`test` `!in-progress`", "1 for you", null)]
    [InlineData("`prompt` `!ready` `blocked:2026-10-05`", "1 for you", null)]
    // The run's: ready to queue.
    [InlineData("`prompt` `!ready`", null, "1 to queue")]
    // Neither: not ready yet, or a manual task something else blocks.
    [InlineData("`task` `!draft`", null, null)]
    [InlineData("`prompt` `!draft`", null, null)]
    [InlineData("`task` `!ready` `blocked:2026-10-05`", null, null)]
    public async Task A_plan_says_what_waits_on_the_person_and_what_can_be_queued(string entry, string? forYou, string? toQueue)
    {
        var (host, pane, _) = await RenderAsync($"# One +alpha\n{entry}\n");
        using var _host = host;

        Assert.Equal(forYou, Row(pane, "alpha").QuerySelector("[data-testid='plan-rail-for-you']")?.TextContent);
        Assert.Equal(toQueue, Row(pane, "alpha").QuerySelector("[data-testid='plan-rail-to-queue']")?.TextContent);
    }
}
