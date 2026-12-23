using AngleSharp.Dom;
using Bunit;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// The tag group in the backlog filter bar.
/// <para>
/// Modelled on the scopes beside it rather than on the statuses opposite, and for
/// the reason that governs everything here: an entry has one status and any number
/// of tags. So a row is counted under every tag it wears, the counts sum past the
/// row count on purpose, "narrow to this tag" asks whether the row <em>carries</em>
/// the tag rather than whether it <em>is</em> it — and any number of chips can be
/// pressed at once, which is what leaves the group with no "All" chip of its own:
/// with nothing pressed the list is already everything, so a chip to say so would
/// be a second "All" on a bar that already has one.
/// </para>
/// <para>
/// Values are lower-cased exactly as <c>EntryTextParser</c> stores a tag: bare for a
/// general tag, with its <c>@</c> for a person and its <c>+</c> for a plan tag. The
/// leading <c>#</c> is on the chip's label only, which is how a general tag reads
/// everywhere else on this screen.
/// </para>
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class TagFilterTests
{
    private const string Chip = "[data-testid='tag-filter-option']";

    private static string RowTestId(EntryRow row) => $"entry-list-{(row.Id ?? row.Key)}";

    /// <summary>Four entries: one tagged <c>#sync</c>, one tagged <c>#desktop</c>,
    /// one wearing both, and one wearing neither. Every case in this file is some
    /// question about that shape.</summary>
    private static async Task<(TasksPaneHost Host, EntryRow Sync, EntryRow Desktop, EntryRow Both, EntryRow None)> FourAsync()
    {
        var host = await TasksPaneHost.CreateAsync();

        var sync = await host.WriteEntryAsync("# Provision the box\n`task` `!ready` `@platform` `#sync`\n");
        var desktop = await host.WriteEntryAsync("# Draft the invite\n`task` `!ready` `@platform` `#desktop`\n");
        var both = await host.WriteEntryAsync("# Deploy it\n`task` `!draft` `@platform` `#sync` `#desktop`\n");
        var none = await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `@platform`\n");

        // Writing leaves the last entry open, and an open entry is pinned into view
        // whatever the filters say. Nothing here is about that row's stickiness.
        await host.State.SelectAsync(null);

        return (host, sync, desktop, both, none);
    }

    [Fact]
    public async Task The_options_are_the_tags_people_actually_typed()
    {
        var (host, _, _, _, _) = await FourAsync();
        using var _host = host;

        Assert.Equal(
            ["#desktop", "#sync", "Untagged"],
            host.State.TagFilters.Select(option => option.Label));

        // Bare and lower-cased on the wire, hash on the label only.
        Assert.Equal(
            ["desktop", "sync", TasksDesktopState.UntaggedTag],
            host.State.TagFilters.Select(option => option.Value));
    }

    /// <summary>The duplicate the bar used to carry. Two chips reading "All" a group
    /// apart is one chip too many, and the tag group's is the one with nothing left
    /// to do: unpressing every tag is what "all of them" means now, so the chip that
    /// used to say it is a control for a state the group already has.</summary>
    [Fact]
    public async Task The_bar_carries_one_All_chip_and_it_belongs_to_the_statuses()
    {
        var (host, _, _, _, _) = await FourAsync();
        using var _host = host;

        var pane = host.Render();

        var all = pane
            .FindAll(".filter-bar button")
            .Where(chip => chip.TextContent.Trim() == "All")
            .ToList();

        Assert.Single(all);
        Assert.NotNull(all[0].Closest(".filter-group--status"));

        // And nothing in the tag group is pretending to be one.
        Assert.DoesNotContain(host.State.TagFilters, option => option.Label == "All");
        Assert.DoesNotContain(host.State.TagFilters, option => option.Value.Length == 0);
        Assert.DoesNotContain(
            pane.FindAll(Chip),
            chip => chip.TextContent.StartsWith("All", StringComparison.Ordinal));
    }

    /// <summary>A tag counts occurrences. Two entries wear <c>#sync</c> and two wear
    /// <c>#desktop</c> across four rows, so the tag counts sum to more than the pool —
    /// which is right, because each one answers "how much is still to do over there"
    /// rather than "what is my share". Nothing in this fixture is finished, so the
    /// open count is the whole count and the completed half is zero throughout.</summary>
    [Fact]
    public async Task The_counts_are_per_tag()
    {
        var (host, _, _, _, _) = await FourAsync();
        using var _host = host;

        Assert.Equal(2, Option(host, "sync").OpenCount);
        Assert.Equal(2, Option(host, "desktop").OpenCount);
        Assert.Equal(1, Option(host, TasksDesktopState.UntaggedTag).OpenCount);

        Assert.All(host.State.TagFilters, option => Assert.Equal(0, option.CompletedCount));
    }

    /// <summary>The other half of "how much is over there": a count is about the pool,
    /// so neither another tag nor the status moves it. A chip whose count shrank as its
    /// neighbours were pressed would be answering "what is left" — a different
    /// question, and one the list below already answers.</summary>
    [Fact]
    public async Task A_count_does_not_move_when_a_tag_or_the_status_does()
    {
        var (host, _, _, _, _) = await FourAsync();
        using var _host = host;

        host.State.ToggleTagFilter("desktop");
        host.State.SetStatusFilter("ready");

        Assert.Equal(2, Option(host, "sync").OpenCount);
        Assert.Equal(2, Option(host, "desktop").OpenCount);
        Assert.Equal(1, Option(host, TasksDesktopState.UntaggedTag).OpenCount);
    }

    /// <summary>The scopes are what the pool <em>is</em>, though, the way the
    /// repository scope always was: a plan whose only open entry is a draft has
    /// nothing to offer under "Ready in a plan", so it has no chip there — pressing one
    /// would only ever have emptied the list.</summary>
    [Fact]
    public async Task A_scope_decides_which_tags_the_bar_offers_and_their_counts()
    {
        using var host = await TasksPaneHost.CreateAsync();

        await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `+docs`\n");
        await host.WriteEntryAsync("# Publish it\n`task` `!draft` `+release` `+docs`\n");
        await host.WriteEntryAsync("# Renew the certificate\n`task` `!ready`\n");
        await host.State.SelectAsync(null);

        Assert.Equal(1, Option(host, "+release").OpenCount);
        Assert.Equal(2, Option(host, "+docs").OpenCount);

        host.State.SetReadyInPlanFilter(true);

        Assert.DoesNotContain(host.State.TagFilters, option => option.Value == "+release");
        Assert.Equal(1, Option(host, "+docs").OpenCount);

        host.State.SetReadyInPlanFilter(false);

        Assert.Equal(1, Option(host, "+release").OpenCount);
        Assert.Equal(2, Option(host, "+docs").OpenCount);
    }

    /// <summary>The bar's chip wears the same kind as the row chip it filters for,
    /// read off the stored value the way <c>TagChip</c> reads its own — so a person,
    /// a plan and a general tag read apart on the bar without the reader having to
    /// find the sigil. "Untagged" names no tag and is general.</summary>
    [Fact]
    public async Task A_filter_chip_wears_the_kind_of_the_tag_it_filters_for()
    {
        using var host = await TasksPaneHost.CreateAsync();

        await host.WriteEntryAsync("# Ship it @bob +release-q4\n`task` `!ready` `@platform` `#sync`\n");
        await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `@platform`\n");
        await host.State.SelectAsync(null);

        var pane = host.Render();
        var chips = pane.FindAll(Chip);

        // "No plan" leads, then ordinal order puts the sigilled kinds first, then
        // the bare general tag, then the chip that names no tag at all.
        Assert.Equal(["No plan", "+release-q4", "@bob", "#sync", "Untagged"], chips.Select(chip => chip.TextContent.TrimEnd('1')));

        Assert.Contains("chip--tag-plan", chips[0].ClassList);
        Assert.Contains("chip--tag-plan", chips[1].ClassList);
        Assert.Contains("chip--tag-person", chips[2].ClassList);
        Assert.Contains("chip--tag-general", chips[3].ClassList);
        Assert.Contains("chip--tag-general", chips[4].ClassList);

        // One kind each, never two.
        Assert.All(chips, chip => Assert.Single(
            chip.ClassList,
            name => name.StartsWith("chip--tag-", StringComparison.Ordinal)));
    }

    private const string ProgressClass = "chip--progress";

    /// <summary>A plan chip draws how far along the plan is: a line along its bottom
    /// edge filled to the finished share of the entries the chip and its tooltip
    /// count — not points — rounded down, so only a finished plan reads full. Every
    /// chip that names no plan carries nothing, "No plan" included, though it wears
    /// the plan's kind.</summary>
    [Fact]
    public async Task A_plan_chip_carries_the_finished_share_of_its_entries_and_no_other_chip_does()
    {
        using var host = await TasksPaneHost.CreateAsync();

        await host.WriteEntryAsync("# Ship it @bob +release-q4\n`task` `!ready` `@platform` `#sync`\n");
        await host.WriteEntryAsync("# Wire it +release-q4\n`task` `!done` `completed:2026-09-22` `@platform`\n");
        await host.WriteEntryAsync("# Test it +release-q4\n`task` `!done` `completed:2026-09-23` `@platform`\n");
        await host.WriteEntryAsync("# Plan it +roadmap\n`task` `!ready` `@platform`\n");
        await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `@platform`\n");
        await host.State.SelectAsync(null);

        Assert.Equal((1, 2), (Option(host, "+release-q4").OpenCount, Option(host, "+release-q4").CompletedCount));
        Assert.Equal((1, 0), (Option(host, "+roadmap").OpenCount, Option(host, "+roadmap").CompletedCount));

        var pane = host.Render();
        var chips = pane.FindAll(Chip);

        Assert.Equal(
            ["No plan", "+release-q4", "+roadmap", "@bob", "#sync", "Untagged"],
            chips.Select(chip => chip.TextContent.TrimEnd('1', '2')));

        var release = chips[1];
        Assert.Contains(ProgressClass, release.ClassList);
        Assert.Contains("chip--tag-plan", release.ClassList);
        Assert.Equal("--chip-progress: 66%", release.GetAttribute("style"));
        Assert.Equal("+release-q41", release.TextContent);

        // Nothing finished yet is the empty line, the track alone.
        Assert.Contains(ProgressClass, chips[2].ClassList);
        Assert.Equal("--chip-progress: 0%", chips[2].GetAttribute("style"));

        foreach (var chip in new[] { chips[0], chips[3], chips[4], chips[5] })
        {
            Assert.DoesNotContain(ProgressClass, chip.ClassList);
            Assert.False(chip.HasAttribute("style"), $"{chip.TextContent} carries a style");
        }
    }

    /// <summary>The pressed plan moves into its pair with the copy, and keeps its line
    /// there, at the same share.</summary>
    [Fact]
    public async Task The_pressed_plan_in_its_pair_keeps_its_progress()
    {
        using var host = await TasksPaneHost.CreateAsync();

        await host.WriteEntryAsync("# Ship it +release-q4\n`task` `!ready` `@platform`\n");
        await host.WriteEntryAsync("# Wire it +release-q4\n`task` `!done` `completed:2026-09-22` `@platform`\n");
        await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `@platform`\n");
        await host.State.SelectAsync(null);

        host.State.ToggleTagFilter("+release-q4");
        var pane = host.Render();

        var chip = pane.Find("#tag-filter-strip > [data-testid='tag-filter-plan-pair']").FirstElementChild!;
        Assert.Equal("true", chip.GetAttribute("aria-pressed"));
        Assert.Contains("chip--active", chip.ClassList);
        Assert.Contains(ProgressClass, chip.ClassList);
        Assert.Equal("--chip-progress: 50%", chip.GetAttribute("style"));
    }

    /// <summary>A plan held on the bar with nothing under it reads 0 rather than
    /// dividing by nothing; one whose every entry is finished reads full.</summary>
    [Fact]
    public async Task A_shown_plan_at_nothing_reads_empty_and_a_finished_one_reads_full()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;
        await host.WriteEntryAsync("# Wire it +plan-done\n`task` `!done` `completed:2026-09-22` `@platform`\n");
        await host.State.SelectAsync(null);

        host.State.ShowPlan("+e2e");
        var pane = host.Render();

        var held = pane.Find("[data-testid='tag-filter-plan-pair']").FirstElementChild!;
        Assert.StartsWith("+e2e", held.TextContent, StringComparison.Ordinal);
        Assert.Contains(ProgressClass, held.ClassList);
        Assert.Equal("--chip-progress: 0%", held.GetAttribute("style"));

        host.State.ShowPlan("+plan-done");
        pane.Render();

        var finished = pane.Find("[data-testid='tag-filter-plan-pair']").FirstElementChild!;
        Assert.StartsWith("+plan-done", finished.TextContent, StringComparison.Ordinal);
        Assert.Equal("--chip-progress: 100%", finished.GetAttribute("style"));
    }

    [Fact]
    public async Task The_chips_are_a_multi_select_group()
    {
        var (host, _, _, _, _) = await FourAsync();
        using var _host = host;

        var pane = host.Render();
        var chips = pane.FindAll(Chip);

        Assert.Equal(3, chips.Count);

        // The same gesture as the My Day and Ready in a plan scopes: a state of its own that
        // stays on until it is pressed again, so aria-pressed rather than the
        // aria-checked the statuses opposite carry.
        Assert.All(chips, chip => Assert.Equal("button", chip.LocalName));
        Assert.All(chips, chip => Assert.Equal("false", chip.GetAttribute("aria-pressed")));

        var group = pane.Find("[aria-label='Filter by tag']");

        Assert.Equal("group", group.GetAttribute("role"));
        Assert.Empty(group.QuerySelectorAll("[role='radio']"));
        Assert.Empty(group.QuerySelectorAll("[aria-checked]"));
    }

    /// <summary>The group carries a modifier while anything is picked, and that class
    /// is what keeps the selection undoable on a narrow column.
    /// <para>
    /// The 38rem step in <c>app.css</c> drops the whole group to save the width, on
    /// the argument that a row's own tag is the better control down there. That
    /// argument survives the move to a set only while nothing is picked: a row's tag
    /// now adds and removes itself alone rather than putting every row back, and
    /// "Untagged" is on no row at all, so a selection holding it would have had no
    /// control left on screen. With the modifier the step keeps the pressed chips and
    /// hides the rest — the reminder and the way back, without the strip of every tag
    /// in the backlog the step exists to avoid.
    /// </para>
    /// <para>
    /// The CSS itself is out of bUnit's reach; what is pinned here is the hook it
    /// hangs on, which is the half that can silently stop being written.
    /// </para>
    /// </summary>
    [Fact]
    public async Task The_group_says_when_something_is_picked_so_the_narrow_column_can_keep_it()
    {
        var (host, _, _, _, _) = await FourAsync();
        using var _host = host;

        var pane = host.Render();

        var group = pane.Find("[aria-label='Filter by tag']");
        Assert.DoesNotContain("filter-group--tags--picked", group.GetAttribute("class"));

        // "Untagged" — third of #desktop, #sync, Untagged — is the case with no row
        // chip anywhere, so it is the one the modifier has to cover.
        await pane.FindAll(Chip)[2].ClickAsync(new());

        Assert.Equal([TasksDesktopState.UntaggedTag], host.State.SelectedTags);
        Assert.Contains(
            "filter-group--tags--picked",
            pane.Find("[aria-label='Filter by tag']").GetAttribute("class"));

        // And it goes again with the last chip, so an untouched bar is never paying
        // for the group at that width.
        await pane.FindAll(Chip)[2].ClickAsync(new());

        Assert.Empty(host.State.SelectedTags);
        Assert.DoesNotContain(
            "filter-group--tags--picked",
            pane.Find("[aria-label='Filter by tag']").GetAttribute("class"));
    }

    [Fact]
    public async Task Pressing_a_tag_narrows_the_list_to_the_entries_wearing_it()
    {
        var (host, sync, desktop, both, none) = await FourAsync();
        using var _host = host;

        var pane = host.Render();
        await pane.FindAll(Chip)[1].ClickAsync(new());

        Assert.Equal(["sync"], host.State.SelectedTags);
        Assert.Equal([sync, both], host.State.FilteredRows);

        Assert.Single(pane.FindAll($"[data-testid='{RowTestId(sync)}']"));
        Assert.Empty(pane.FindAll($"[data-testid='{RowTestId(desktop)}']"));
        Assert.Empty(pane.FindAll($"[data-testid='{RowTestId(none)}']"));

        Assert.Equal("true", pane.FindAll(Chip)[1].GetAttribute("aria-pressed"));
        Assert.Equal("false", pane.FindAll(Chip)[0].GetAttribute("aria-pressed"));
    }

    /// <summary>Two chips pressed is a union rather than an intersection, and that is
    /// the only reading a tag can have: an entry wears any number of them, so "under
    /// #sync and under #desktop" is a question about one row, while "#sync or
    /// #desktop" is a question about where work is filed — which is what the bar is
    /// for.</summary>
    [Fact]
    public async Task Two_pressed_tags_list_the_entries_wearing_either_of_them()
    {
        var (host, sync, desktop, both, none) = await FourAsync();
        using var _host = host;

        var pane = host.Render();
        await pane.FindAll(Chip)[0].ClickAsync(new());
        await pane.FindAll(Chip)[1].ClickAsync(new());

        Assert.Equal(
            ["desktop", "sync"],
            host.State.SelectedTags.OrderBy(tag => tag, StringComparer.Ordinal));

        Assert.Equal([sync, desktop, both], host.State.FilteredRows);
        Assert.Empty(pane.FindAll($"[data-testid='{RowTestId(none)}']"));

        // Both of them say so, rather than the last one pressed taking the state off
        // the first.
        Assert.Equal("true", pane.FindAll(Chip)[0].GetAttribute("aria-pressed"));
        Assert.Equal("true", pane.FindAll(Chip)[1].GetAttribute("aria-pressed"));
    }

    /// <summary>Pressing a pressed chip subtracts one tag rather than clearing the
    /// selection. Additive in both directions is what makes the group usable without
    /// an "All" chip to reset it.</summary>
    [Fact]
    public async Task Pressing_a_pressed_tag_removes_only_that_tag()
    {
        var (host, sync, desktop, both, _) = await FourAsync();
        using var _host = host;

        var pane = host.Render();
        await pane.FindAll(Chip)[0].ClickAsync(new());
        await pane.FindAll(Chip)[1].ClickAsync(new());
        await pane.FindAll(Chip)[1].ClickAsync(new());

        Assert.Equal(["desktop"], host.State.SelectedTags);
        Assert.Equal([desktop, both], host.State.FilteredRows);

        Assert.Equal("true", pane.FindAll(Chip)[0].GetAttribute("aria-pressed"));
        Assert.Equal("false", pane.FindAll(Chip)[1].GetAttribute("aria-pressed"));

        Assert.Empty(pane.FindAll($"[data-testid='{RowTestId(sync)}']"));
    }

    /// <summary>No chip pressed is the whole list, and there is no chip that has to be
    /// pressed to get there. That is the sentence the "All" chip used to occupy the
    /// bar to say.</summary>
    [Fact]
    public async Task With_no_tag_pressed_everything_the_other_filters_leave_is_listed()
    {
        var (host, _, _, _, _) = await FourAsync();
        using var _host = host;

        var pane = host.Render();

        Assert.Empty(host.State.SelectedTags);
        Assert.Equal(4, host.State.FilteredRows.Count);

        // And pressing a chip and unpressing it lands back here rather than in a
        // state only an "All" chip could leave.
        await pane.FindAll(Chip)[1].ClickAsync(new());
        await pane.FindAll(Chip)[1].ClickAsync(new());

        Assert.Empty(host.State.SelectedTags);
        Assert.Equal(4, host.State.FilteredRows.Count);
    }

    /// <summary>The multi-tag row is the case a status filter never has: it is under
    /// <c>#sync</c> and under <c>#desktop</c>, and pressing either one keeps it.</summary>
    [Fact]
    public async Task An_entry_wearing_two_tags_is_under_both_of_them()
    {
        var (host, _, _, both, _) = await FourAsync();
        using var _host = host;

        host.State.ToggleTagFilter("sync");
        Assert.Contains(both, host.State.FilteredRows);

        host.State.ToggleTagFilter("sync");
        host.State.ToggleTagFilter("desktop");
        Assert.Contains(both, host.State.FilteredRows);
    }

    [Fact]
    public async Task Untagged_is_the_entries_carrying_no_tag_at_all()
    {
        var (host, _, _, _, none) = await FourAsync();
        using var _host = host;

        host.State.ToggleTagFilter(TasksDesktopState.UntaggedTag);

        Assert.Equal([none], host.State.FilteredRows);
    }

    /// <summary>"Untagged" is a chip on the same terms as the rest, which means it
    /// joins the union rather than fighting it: "the sync work and the work nobody
    /// has filed yet" is one question.</summary>
    [Fact]
    public async Task Untagged_joins_the_union_like_any_other_tag()
    {
        var (host, sync, desktop, both, none) = await FourAsync();
        using var _host = host;

        host.State.ToggleTagFilter("sync");
        host.State.ToggleTagFilter(TasksDesktopState.UntaggedTag);

        Assert.Equal([sync, both, none], host.State.FilteredRows);
        Assert.DoesNotContain(desktop, host.State.FilteredRows);
    }

    /// <summary>Orthogonal to the rest of the bar: a tag narrows what the scopes and
    /// the status have already left in view instead of replacing any of them.</summary>
    [Fact]
    public async Task A_tag_composes_with_the_status_filter_rather_than_replacing_it()
    {
        var (host, sync, _, _, _) = await FourAsync();
        using var _host = host;

        // Nothing in the fixture carries a `repo:`, so the Brain scope is on and
        // holding all four — which is the point: it is still a live scope while the
        // tag and the status do the narrowing.
        host.State.SetBrainFilter();
        host.State.SetStatusFilter("ready");
        host.State.ToggleTagFilter("sync");

        // The other #sync entry is a draft, so status takes it; the other ready
        // entries are not tagged #sync, so the tag takes those.
        Assert.Equal([sync], host.State.FilteredRows);

        Assert.True(host.State.BrainInScope);
        Assert.Equal("ready", host.State.SelectedStatusFilterWire);
    }

    /// <summary>Filters that between them ask for nothing say so as filters, not as
    /// an empty backlog — there are entries here, and the bar above is what is hiding
    /// them.</summary>
    [Fact]
    public async Task Tags_that_match_nothing_show_the_filtered_empty_state()
    {
        var (host, _, _, _, _) = await FourAsync();
        using var _host = host;

        host.State.ToggleTagFilter(TasksDesktopState.UntaggedTag);
        host.State.SetStatusFilter("draft");

        var pane = host.Render();

        Assert.Empty(host.State.FilteredRows);
        Assert.Contains(
            "Nothing matches these filters",
            pane.Find("[data-testid='empty-state']").TextContent);
    }

    /// <summary>A tag stops existing when the last entry wearing it drops it, and a
    /// selection pointing at nothing would filter the list to nothing with no chip
    /// on screen saying why. The tags beside it in the selection are untouched: one
    /// tag left the bar, not the reader's whole question.</summary>
    [Fact]
    public async Task A_tag_that_stopped_existing_leaves_the_selection_and_the_rest_stays()
    {
        var (host, sync, desktop, both, _) = await FourAsync();
        using var _host = host;

        host.State.ToggleTagFilter("sync");
        host.State.ToggleTagFilter("desktop");
        Assert.Equal(3, host.State.FilteredRows.Count);

        await Retag(host, sync, "# Provision the box\n`task` `!ready` `@platform`\n");
        await Retag(host, both, "# Deploy it\n`task` `!draft` `@platform` `#desktop`\n");

        Assert.Equal(["desktop"], host.State.SelectedTags);
        Assert.DoesNotContain(host.State.TagFilters, option => option.Value == "sync");
        Assert.Equal([desktop, both], host.State.FilteredRows);
    }

    /// <summary>Nothing on the bar for a backlog nobody tagged. The group is built
    /// out of what people typed, so with nothing typed there is nothing to build.</summary>
    [Fact]
    public async Task The_group_is_absent_while_nothing_carries_a_tag()
    {
        using var host = await TasksPaneHost.CreateAsync();

        await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `@platform`\n");
        await host.State.SelectAsync(null);

        Assert.Empty(host.State.TagFilters);

        var pane = host.Render();

        Assert.Empty(pane.FindAll(Chip));
        Assert.Empty(pane.FindAll("[aria-label='Filter by tag']"));

        // The two groups that are always there are untouched.
        Assert.Single(pane.FindAll("[aria-label='Filter by status']"));
        Assert.Single(pane.FindAll("[aria-label='Scope']"));
    }

    // ---- What finished work contributes to the bar ----------------------------
    //
    // Not a chip. The bar is a set of places live work can be filed, and a tag whose
    // every entry is already finished is not one of them — it is a dead end wearing
    // the same shape as a destination. So a tag earns its chip from the entries
    // still in play, and only from those.
    //
    // The count follows the same reading. The number on the chip is the open count
    // — "how much is still to do over there" — and what is finished is counted
    // separately and carried by the tooltip. The list still shows finished entries
    // with no status pressed, so pressing the chip can list more rows than its
    // number; the tooltip is what says so before the reader is surprised by it.

    /// <summary>Two tags typed, one of them only ever on an entry that is done. Only
    /// the live one is offered.</summary>
    [Fact]
    public async Task A_tag_only_finished_entries_wear_is_not_offered()
    {
        using var host = await TasksPaneHost.CreateAsync();

        await host.WriteEntryAsync("# Provision the box\n`task` `!ready` `@platform` `#sync`\n");
        await host.WriteEntryAsync("# Run the QA pass\n`task` `!done` `completed:2026-09-22` `@platform` `#qascenario1`\n");
        await host.State.SelectAsync(null);

        Assert.Equal(
            ["#sync"],
            host.State.TagFilters.Select(option => option.Label));

        var pane = host.Render();

        Assert.Equal(["#sync1"], pane.FindAll(Chip).Select(chip => chip.TextContent));
    }

    /// <summary>Archived is finished on the same terms as done — the two are one
    /// state as far as this bar is concerned, which is the pair
    /// <c>ImportPlan.Command</c> already reads as "there is nothing left to do
    /// here".</summary>
    [Fact]
    public async Task Archived_is_finished_on_the_same_terms_as_done()
    {
        using var host = await TasksPaneHost.CreateAsync();

        await host.WriteEntryAsync("# Provision the box\n`task` `!ready` `@platform` `#sync`\n");
        await host.WriteEntryAsync("# Retire the box\n`task` `!archived` `completed:2026-09-22` `@platform` `#legacy`\n");
        await host.State.SelectAsync(null);

        Assert.Equal(
            ["#sync"],
            host.State.TagFilters.Select(option => option.Label));
    }

    /// <summary>One entry still wearing it is enough to keep the chip. The chip's
    /// face counts that one — the open work — and the finished entry goes to the
    /// tooltip, so the number says what is left and the tooltip says why pressing
    /// the chip lists two.</summary>
    [Fact]
    public async Task One_live_entry_keeps_the_chip_and_the_face_counts_only_the_open_work()
    {
        using var host = await TasksPaneHost.CreateAsync();

        var live = await host.WriteEntryAsync("# Provision the box\n`task` `!ready` `@platform` `#sync`\n");
        var finished = await host.WriteEntryAsync("# Draft the invite\n`task` `!done` `completed:2026-09-22` `@platform` `#sync`\n");
        await host.State.SelectAsync(null);

        Assert.Equal(1, Option(host, "sync").OpenCount);
        Assert.Equal(1, Option(host, "sync").CompletedCount);

        var pane = host.Render();
        var chip = Assert.Single(pane.FindAll(Chip));

        Assert.Equal("#sync1", chip.TextContent);
        Assert.Equal("Filter by #sync — 1 open, 1 completed", chip.GetAttribute("title"));

        // The list behind the chip still holds both, which is what the tooltip
        // exists to warn of — and the act on the tooltip turns around with the chip.
        await chip.ClickAsync(new());

        Assert.Equal(
            [live.Id, finished.Id],
            host.State.FilteredRows.Select(row => row.Id));
        Assert.Equal(
            "Stop filtering by #sync — 1 open, 1 completed",
            pane.Find(Chip).GetAttribute("title"));
    }

    /// <summary>A chip with nothing finished behind it does not explain a zero: the
    /// tooltip carries the open count alone.</summary>
    [Fact]
    public async Task The_tooltip_leaves_the_completed_clause_off_while_nothing_is_finished()
    {
        var (host, _, _, _, _) = await FourAsync();
        using var _host = host;

        var pane = host.Render();

        Assert.Equal(
            ["Filter by #desktop — 2 open", "Filter by #sync — 2 open", "Filter by Untagged — 1 open"],
            pane.FindAll(Chip).Select(chip => chip.GetAttribute("title")));
    }

    /// <summary>"Untagged" is a chip like any other, so it wants a live entry behind
    /// it too, and splits its count the same way once it has one.</summary>
    [Fact]
    public async Task Untagged_wants_a_live_entry_carrying_no_tag()
    {
        using var host = await TasksPaneHost.CreateAsync();

        await host.WriteEntryAsync("# Provision the box\n`task` `!ready` `@platform` `#sync`\n");
        var finished = await host.WriteEntryAsync("# Write the runbook\n`task` `!done` `completed:2026-09-22` `@platform`\n");
        await host.WriteEntryAsync("# Retire the runbook\n`task` `!done` `completed:2026-09-22` `@platform`\n");
        await host.State.SelectAsync(null);

        Assert.Equal(["#sync"], host.State.TagFilters.Select(option => option.Label));

        // Reopen one untagged entry and it is somewhere to go again: the face counts
        // that one, and the other finished entry is the tooltip's.
        await Retag(host, finished, "# Write the runbook\n`task` `!ready` `@platform`\n");

        Assert.Equal(["#sync", "Untagged"], host.State.TagFilters.Select(option => option.Label));
        Assert.Equal(1, Option(host, TasksDesktopState.UntaggedTag).OpenCount);
        Assert.Equal(1, Option(host, TasksDesktopState.UntaggedTag).CompletedCount);
    }

    /// <summary>The whole group goes when the only tags in scope are on finished
    /// entries — the same disappearance as a backlog nobody tagged, for the same
    /// reason: there is nothing there to file anything under.</summary>
    [Fact]
    public async Task The_group_is_absent_while_only_finished_entries_carry_tags()
    {
        using var host = await TasksPaneHost.CreateAsync();

        await host.WriteEntryAsync("# Run the QA pass\n`task` `!done` `completed:2026-09-22` `@platform` `#qascenario1`\n");
        await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `@platform`\n");
        await host.State.SelectAsync(null);

        Assert.Empty(host.State.TagFilters);

        var pane = host.Render();

        Assert.Empty(pane.FindAll(Chip));
        Assert.Empty(pane.FindAll("[aria-label='Filter by tag']"));
    }

    /// <summary>Finishing the last entry wearing a pressed tag takes the chip away,
    /// and the selection goes with it rather than leaving the reader holding a filter
    /// that is no longer on the bar. Same fallback as a tag someone deleted — see
    /// <see cref="A_tag_that_stopped_existing_leaves_the_selection_and_the_rest_stays"/>.</summary>
    [Fact]
    public async Task Finishing_the_last_entry_wearing_a_pressed_tag_drops_it_from_the_selection()
    {
        using var host = await TasksPaneHost.CreateAsync();

        var sync = await host.WriteEntryAsync("# Provision the box\n`task` `!ready` `@platform` `#sync`\n");
        await host.WriteEntryAsync("# Draft the invite\n`task` `!ready` `@platform` `#desktop`\n");
        await host.State.SelectAsync(null);

        host.State.ToggleTagFilter("sync");

        Assert.Equal(["sync"], host.State.SelectedTags);

        await Retag(host, sync, "# Provision the box\n`task` `!done` `completed:2026-09-22` `@platform` `#sync`\n");

        Assert.Empty(host.State.SelectedTags);
        Assert.Equal(["#desktop"], host.State.TagFilters.Select(option => option.Label));

        // Back to everything, which still includes the entry that was just finished.
        Assert.Equal(2, host.State.FilteredRows.Count);
    }

    /// <summary>What the chips leave out, the list keeps. Narrowing the bar was a
    /// decision about which tags are worth offering, not about which entries
    /// exist — the scope, the status chips and the rows are all where they
    /// were.</summary>
    [Fact]
    public async Task The_rest_of_the_screen_is_untouched_by_what_the_chips_leave_out()
    {
        using var host = await TasksPaneHost.CreateAsync();

        await host.WriteEntryAsync("# Run the QA pass\n`task` `!done` `completed:2026-09-22` `@qa` `#qascenario1`\n");
        await host.WriteEntryAsync("# Provision the box\n`task` `!ready` `@platform` `#sync`\n");
        await host.State.SelectAsync(null);

        // The finished entry is still an entry. Only the tag chips were narrowed.
        Assert.Equal(2, host.State.FilteredRows.Count);
        Assert.Equal(2, host.State.ScopedRows.Count);

        var pane = host.Render();

        Assert.Single(pane.FindAll("[aria-label='Filter by tag']"));
        Assert.Single(pane.FindAll("[aria-label='Filter by status']"));
        Assert.Single(pane.FindAll("[aria-label='Scope']"));
    }

    // ---- The tags on the rows -------------------------------------------------
    //
    // The other half of the feature, and the half that carries it on a narrow
    // column: the tag group leaves the bar below 38rem, so a row's own tag is both
    // the way into the selection and — pressed again — the only way back out.

    /// <summary>The row's tags, by the class the library has always drawn them
    /// with — the same hook <c>TaskListTests</c> reads them through.</summary>
    private static IReadOnlyList<AngleSharp.Dom.IElement> RowTags(
        IRenderedComponent<TasksPane> pane,
        EntryRow row) =>
        pane.FindAll($"[data-testid='{RowTestId(row)}'] .task-item__tag .tag-chip__label");

    [Fact]
    public async Task A_rows_tags_are_controls_that_say_what_pressing_them_does()
    {
        var (host, sync, _, both, none) = await FourAsync();
        using var _host = host;

        var pane = host.Render();

        var chips = RowTags(pane, sync);

        Assert.Single(chips);
        Assert.Equal("button", chips[0].LocalName);
        Assert.Equal("#sync", chips[0].TextContent);

        // The word is the tag; the name is the act.
        Assert.Equal("Filter by #sync", chips[0].GetAttribute("aria-label"));

        // Every tag the row wears, in the order it wears them.
        Assert.Equal(["#sync", "#desktop"], RowTags(pane, both).Select(chip => chip.TextContent));

        // And a row with none has none, rather than an empty strip.
        Assert.Empty(RowTags(pane, none));
    }

    [Fact]
    public async Task Pressing_a_tag_on_a_row_adds_it_to_the_selection()
    {
        var (host, sync, desktop, both, _) = await FourAsync();
        using var _host = host;

        var pane = host.Render();
        await RowTags(pane, sync)[0].ClickAsync(new());

        Assert.Equal(["sync"], host.State.SelectedTags);
        Assert.Equal([sync, both], host.State.FilteredRows);

        Assert.Empty(pane.FindAll($"[data-testid='{RowTestId(desktop)}']"));
    }

    /// <summary>The round trip, and the reason it matters: the group is off the bar
    /// on a narrow column, so the tag on the row is the only control left that can
    /// take itself back out of the selection.</summary>
    [Fact]
    public async Task Pressing_a_selected_tag_on_a_row_takes_it_back_out()
    {
        var (host, sync, _, _, _) = await FourAsync();
        using var _host = host;

        var pane = host.Render();
        await RowTags(pane, sync)[0].ClickAsync(new());

        Assert.Equal(["sync"], host.State.SelectedTags);

        await RowTags(pane, sync)[0].ClickAsync(new());

        Assert.Empty(host.State.SelectedTags);
        Assert.Equal(4, host.State.FilteredRows.Count);
    }

    /// <summary>One gesture on both surfaces. A row's tag and the chip in the bar are
    /// two ways to reach the same set, so pressing one and unpressing the other is a
    /// single conversation rather than two.</summary>
    [Fact]
    public async Task A_row_tag_and_the_chip_in_the_bar_drive_the_same_selection()
    {
        var (host, sync, _, _, _) = await FourAsync();
        using var _host = host;

        var pane = host.Render();
        await RowTags(pane, sync)[0].ClickAsync(new());

        Assert.Equal("true", pane.FindAll(Chip)[1].GetAttribute("aria-pressed"));

        await pane.FindAll(Chip)[1].ClickAsync(new());

        Assert.Empty(host.State.SelectedTags);
    }

    /// <summary>Filtering by a tag is not opening the entry it was on. The row's own
    /// button is what opens it, and the tag's click stops before it gets there.</summary>
    [Fact]
    public async Task Pressing_a_tag_does_not_open_the_entry()
    {
        var (host, sync, _, _, _) = await FourAsync();
        using var _host = host;

        var pane = host.Render();
        await RowTags(pane, sync)[0].ClickAsync(new());

        Assert.Null(host.State.SelectedRow);
    }

    /// <summary>A row with tags draws its metadata line beside the button that opens
    /// it rather than inside it, because a button cannot hold a button — and into a
    /// box that stands where the button stood, so the row keeps its shape. The
    /// pickers are the proof: they are the row's own children and stay on its one
    /// line. <c>TaskListTests</c> pins the arrangement in full.</summary>
    [Fact]
    public async Task A_tagged_rows_metadata_line_leaves_the_button()
    {
        var (host, sync, _, _, none) = await FourAsync();
        using var _host = host;

        var pane = host.Render();

        var tagged = pane.Find($"[data-testid='{RowTestId(sync)}']");

        Assert.Null(tagged.QuerySelector(".task-item__body .task-item__meta"));
        Assert.NotNull(tagged.QuerySelector(".task-item__line .task-item__meta"));

        // The row's pickers did not follow it. They sit in the host's action slot,
        // which is a child of the row and not of the box the line went into — the
        // difference between the metadata moving and the whole right-hand side of
        // the row moving with it.
        var pickers = tagged.QuerySelector(".entry-row__pickers");

        Assert.NotNull(pickers);
        Assert.Null(pickers!.Closest(".task-item__line"));

        // A row with no tags is untouched — no box at all. That it also keeps its
        // metadata line inside the button is TaskListTests' to say, on a row that
        // has a line to keep: this one has nothing on it but a title.
        var untagged = pane.Find($"[data-testid='{RowTestId(none)}']");

        Assert.Null(untagged.QuerySelector(".task-item__line"));
    }

    /// <summary>Three entries: two plans and one filed under none. The shape the
    /// "No plan" chip answers — see <see cref="No_plan_lists_what_is_filed_under_no_plan"/>.</summary>
    private static async Task<(TasksPaneHost Host, EntryRow Release, EntryRow Import, EntryRow Loose, EntryRow Bare)> PlansAsync()
    {
        var host = await TasksPaneHost.CreateAsync();

        var release = await host.WriteEntryAsync("# Ship it +release-q4\n`task` `!ready` `@platform` `#sync`\n");
        var import = await host.WriteEntryAsync("# Import it +roadmap-import\n`task` `!ready` `@platform`\n");
        var loose = await host.WriteEntryAsync("# Tidy the docs\n`task` `!ready` `@platform` `#sync`\n");
        var bare = await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `@platform`\n");
        await host.State.SelectAsync(null);

        return (host, release, import, loose, bare);
    }

    /// <summary>With many plans in the backlog, the reader wants the work that is
    /// part of none of them. One chip rather than unpressing every plan: the group
    /// is a union, so there is no way to say "not these" with the plan chips
    /// themselves.</summary>
    [Fact]
    public async Task No_plan_lists_what_is_filed_under_no_plan()
    {
        var (host, _, _, loose, bare) = await PlansAsync();
        using var _host = host;

        var noPlan = Option(host, TasksDesktopState.NoPlanTag);

        Assert.Equal("No plan", noPlan.Label);
        Assert.Equal(2, noPlan.OpenCount);

        host.State.ToggleTagFilter(TasksDesktopState.NoPlanTag);

        // Both sides sorted: the keys are random GUIDs, so an unsorted expectation
        // passes only when the two happen to be generated in order.
        Assert.Equal(
            new[] { loose.Key, bare.Key }.Order(),
            host.State.FilteredRows.Select(row => row.Key).Order());
    }

    /// <summary>First in the group, so the one-row strip never pushes it out of
    /// view however many plans follow it — and it reads as a plan chip.</summary>
    [Fact]
    public async Task No_plan_leads_the_group_and_wears_the_plan_kind()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;

        Assert.Equal(TasksDesktopState.NoPlanTag, host.State.TagFilters[0].Value);

        var chip = host.Render().FindAll(Chip)[0];

        Assert.StartsWith("No plan", chip.TextContent, StringComparison.Ordinal);
        Assert.Contains("chip--tag-plan", chip.ClassList);
    }

    /// <summary>A plan chip, "No plan" among them, lets go of the plan pressed
    /// before it: the reader looks at one plan at a time.</summary>
    [Fact]
    public async Task No_plan_and_a_plan_replace_each_other()
    {
        var (host, release, _, loose, bare) = await PlansAsync();
        using var _host = host;

        host.State.ToggleTagFilter(TasksDesktopState.NoPlanTag);
        host.State.ToggleTagFilter("+release-q4");

        Assert.Equal(["+release-q4"], host.State.SelectedTags);
        Assert.Equal([release.Key], host.State.FilteredRows.Select(row => row.Key));

        host.State.ToggleTagFilter(TasksDesktopState.NoPlanTag);

        Assert.Equal([TasksDesktopState.NoPlanTag], host.State.SelectedTags);
        Assert.Equal(
            new[] { loose.Key, bare.Key }.Order(),
            host.State.FilteredRows.Select(row => row.Key).Order());
    }

    /// <summary>Pressing a second plan chip on the bar swaps the plan in view, and
    /// pressing the pressed one lets go of it.</summary>
    [Fact]
    public async Task Pressing_a_plan_chip_unpresses_the_other_plan()
    {
        var (host, _, import, _, _) = await PlansAsync();
        using var _host = host;

        var pane = host.Render();
        AngleSharp.Dom.IElement ChipFor(string value) =>
            pane.FindAll(Chip)[host.State.TagFilters.ToList().FindIndex(option => option.Value == value)];

        await ChipFor("+release-q4").ClickAsync(new());
        await ChipFor("+roadmap-import").ClickAsync(new());

        Assert.Equal(["+roadmap-import"], host.State.SelectedTags);
        Assert.Equal([import], host.State.FilteredRows);
        Assert.Equal("false", ChipFor("+release-q4").GetAttribute("aria-pressed"));
        Assert.Equal("true", ChipFor("+roadmap-import").GetAttribute("aria-pressed"));

        await ChipFor("+roadmap-import").ClickAsync(new());

        Assert.Empty(host.State.SelectedTags);
    }

    /// <summary>Only plans replace each other; a general tag pressed beside a plan
    /// stays pressed when the plan changes.</summary>
    [Fact]
    public async Task Switching_plan_keeps_the_other_tags_pressed()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;

        host.State.ToggleTagFilter("sync");
        host.State.ToggleTagFilter("+release-q4");
        host.State.ToggleTagFilter("+roadmap-import");

        Assert.Equal(
            new[] { "+roadmap-import", "sync" }.Order(),
            host.State.SelectedTags.Order());
    }

    // --- Opened from the roadmap ------------------------------------------------
    //
    // "Open in Tasks" on a roadmap item shows its plan: one press that sets the plan
    // chip and the scope together (roadmap/features.md#reading-and-rescheduling-on-a-timeline).

    /// <summary>The plan pressed before is let go, as a press on another plan chip
    /// lets it go: one plan at a time.</summary>
    [Fact]
    public async Task Showing_a_plan_lets_go_of_the_plan_pressed_before()
    {
        var (host, _, import, _, _) = await PlansAsync();
        using var _host = host;

        host.State.ToggleTagFilter("+release-q4");
        host.State.ShowPlan("+roadmap-import");

        Assert.Equal(["+roadmap-import"], host.State.SelectedTags);
        Assert.Equal("+roadmap-import", host.State.SelectedPlan);
        Assert.Equal([import], host.State.FilteredRows);
    }

    [Fact]
    public async Task Showing_a_plan_keeps_the_people_and_general_tags_pressed()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Ship it @bob +release-q4\n`task` `!ready` `@platform` `#sync`\n");
        await host.WriteEntryAsync("# Import it @bob +roadmap-import\n`task` `!ready` `@platform` `#sync`\n");
        await host.State.SelectAsync(null);

        host.State.ToggleTagFilter("@bob");
        host.State.ToggleTagFilter("sync");
        host.State.ToggleTagFilter("+release-q4");

        host.State.ShowPlan("+roadmap-import");

        Assert.Equal(
            new[] { "+roadmap-import", "@bob", "sync" }.Order(),
            host.State.SelectedTags.Order());
    }

    /// <summary>Unlike a chip, it never toggles: asking for the plan already shown
    /// leaves it shown.</summary>
    [Fact]
    public async Task Showing_the_plan_already_shown_leaves_it_pressed()
    {
        var (host, release, _, _, _) = await PlansAsync();
        using var _host = host;

        host.State.ShowPlan("+release-q4");
        host.State.ShowPlan("+release-q4");

        Assert.Equal(["+release-q4"], host.State.SelectedTags);
        Assert.Equal([release], host.State.FilteredRows);
    }

    /// <summary>The plan and the scope are one decision, so the list is filtered and
    /// the change announced once.</summary>
    [Fact]
    public async Task Showing_a_plan_is_announced_once()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;
        var changes = 0;
        host.State.Changed += () => changes++;

        host.State.ShowPlan("+release-q4");

        Assert.Equal(1, changes);
    }

    /// <summary>A plan no open task carries yet still shows: its chip stays on the bar,
    /// pressed with nothing to count, and the list under it is empty — which says
    /// honestly that nothing is filed under the plan yet.</summary>
    [Fact]
    public async Task A_plan_shown_before_any_task_carries_it_stays_pressed_with_nothing_under_it()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;

        host.State.ShowPlan("+e2e");
        host.State.SetStatusFilter(null);

        Assert.Equal(["+e2e"], host.State.SelectedTags);
        Assert.Empty(host.State.FilteredRows);
        var chip = Assert.Single(host.State.TagFilters, option => option.Value == "+e2e");
        Assert.Equal((0, 0), (chip.OpenCount, chip.CompletedCount));
    }

    /// <summary>A plan whose tasks are all ticked off — what a finished roadmap item
    /// shipped — is held with its finished count, as every other chip counts them, so
    /// the chip does not read "0" over a list of finished work.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_shown_plan_whose_tasks_are_all_finished_counts_them(bool somethingElseIsTagged)
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(somethingElseIsTagged
            ? "# Provision the box\n`task` `!ready` `@platform` `#sync`\n"
            : "# Provision the box\n`task` `!ready` `@platform`\n");
        await host.WriteEntryAsync("# Wire it +plan-done\n`task` `!done` `completed:2026-09-22` `@platform`\n");
        await host.WriteEntryAsync("# Ship it +plan-done\n`task` `!done` `completed:2026-09-23` `@platform`\n");
        await host.State.SelectAsync(null);

        host.State.ShowPlan("+plan-done");

        var chip = Assert.Single(host.State.TagFilters, option => option.Value == "+plan-done");
        Assert.Equal((0, 2), (chip.OpenCount, chip.CompletedCount));
        Assert.Equal(["+plan-done"], host.State.SelectedTags.Where(tag => tag.StartsWith('+')));
    }

    /// <summary>The strip is one row and clips whole chips off its end, so the plan
    /// asked for leads the strip — ahead of "No plan" too, because with every
    /// repository in scope the strip has room for one chip and that one must be the
    /// filter that narrowed the list. Wherever its name sorts, a plan with open tasks
    /// is otherwise where the reader cannot see that filter, nor press it to let go.</summary>
    [Fact]
    public async Task A_shown_plan_with_open_tasks_leads_the_strip()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Start it +alpha\n`task` `!ready` `@platform`\n");
        await host.WriteEntryAsync("# Finish it +zeta\n`task` `!ready` `@platform`\n");
        await host.WriteEntryAsync("# Ask about it @bob\n`task` `!ready` `@platform` `#sync`\n");
        await host.State.SelectAsync(null);

        host.State.ShowPlan("+zeta");

        Assert.Equal(
            ["+zeta", TasksDesktopState.NoPlanTag, "+alpha", "@bob", "sync"],
            host.State.TagFilters.Select(option => option.Value));
        var chip = host.State.TagFilters[0];
        Assert.Equal((1, 0), (chip.OpenCount, chip.CompletedCount));
        Assert.True(host.State.IsTagSelected("+zeta"));
    }

    /// <summary>The same on the rendered strip, whatever scope the list was in before
    /// it was asked: the first chip is the plan asked for, pressed.</summary>
    [Fact]
    public async Task A_shown_plan_is_the_first_chip_on_the_strip_in_every_scope()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs");
        await host.WriteEntryAsync("# Start it +alpha\n`task` `!ready` `@platform`\n");
        await host.WriteEntryAsync("# Finish it +zeta\n`task` `!ready` `@platform`\n");
        await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `@platform`\n");
        await host.State.SelectAsync(null);
        var pane = host.Render();

        string[][] scopes = [["backlog"], []];

        foreach (var scope in scopes)
        {
            host.State.RestoreRepositoryScope(scope);
            host.State.ShowPlan("+zeta");
            pane.Render();

            // The pressed plan leads inside the pair it shares with its copy, so the
            // strip's first item is that pair and the chip is its first part.
            var lead = pane.Find("#tag-filter-strip").FirstElementChild!;
            Assert.Equal("tag-filter-plan-pair", lead.GetAttribute("data-testid"));
            var first = lead.FirstElementChild!;
            Assert.True(first.Matches(Chip));
            Assert.StartsWith("+zeta", first.TextContent, StringComparison.Ordinal);
            Assert.Equal("true", first.GetAttribute("aria-pressed"));
        }
    }

    /// <summary>A plan the reader pressed leads the bar as the plan asked for does, so
    /// it and its copy are never the chip the one-row strip clips; once no plan is
    /// pressed, the bar is in its own order again.</summary>
    [Fact]
    public async Task A_plan_the_reader_pressed_leads_the_bar_until_it_is_let_go()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Start it +alpha\n`task` `!ready` `@platform`\n");
        await host.WriteEntryAsync("# Finish it +zeta\n`task` `!ready` `@platform`\n");
        await host.State.SelectAsync(null);

        host.State.ShowPlan("+zeta");
        host.State.ToggleTagFilter("+alpha");
        host.State.ToggleTagFilter("+zeta");

        Assert.Equal(["+zeta", "+alpha"], host.State.TagFilters.Select(option => option.Value));

        host.State.ToggleTagFilter("+zeta");

        Assert.Equal(["+alpha", "+zeta"], host.State.TagFilters.Select(option => option.Value));
    }

    /// <summary>Requirement "A pressed plan leads the tag strip with its copy",
    /// .devbook/domain/work/requirements.task.md. On the rendered strip: pressing a plan
    /// that is not first makes its pair — the chip and its copy — the strip's first child,
    /// the one components.js reserves width for, and hands the focus back to the chip.</summary>
    [Fact]
    public async Task Pressing_a_plan_further_along()
    {
        // Given a plan chip further along the strip, not first
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;
        host.Context.JSInterop.SetupVoid("backlogFocusTagChip", _ => true);
        var pane = host.Render();

        var before = pane.FindAll($"#tag-filter-strip > {Chip}").ToList();
        var at = before.FindIndex(chip => chip.TextContent.StartsWith("+roadmap-import", StringComparison.Ordinal));
        Assert.True(at > 0);
        var id = before[at].Id;

        // When the person presses it
        before[at].Click();

        // Then it moves to the front with its copy and keeps the focus
        pane.WaitForAssertion(() =>
        {
            var lead = pane.Find("#tag-filter-strip").FirstElementChild!;
            Assert.Equal("tag-filter-plan-pair", lead.GetAttribute("data-testid"));
            Assert.StartsWith("+roadmap-import", lead.FirstElementChild!.TextContent, StringComparison.Ordinal);
            Assert.Equal("true", lead.FirstElementChild!.GetAttribute("aria-pressed"));
            Assert.NotNull(lead.QuerySelector("[data-testid='tag-filter-copy-plan']"));
            Assert.Equal(id, lead.FirstElementChild!.Id);
            Assert.Equal(id, host.Context.JSInterop.Invocations["backlogFocusTagChip"][^1].Arguments[0]);
        });
    }

    /// <summary>The pressed plan takes the lead from "No plan" too, which follows it
    /// rather than going anywhere further down.</summary>
    [Fact]
    public async Task A_pressed_plan_leads_with_no_plan_straight_after_it()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;

        host.State.ToggleTagFilter("+roadmap-import");

        Assert.Equal(
            ["+roadmap-import", TasksDesktopState.NoPlanTag],
            host.State.TagFilters.Take(2).Select(option => option.Value));
    }

    /// <summary>
    /// A press that moves the chip hands the focus back to it. Pressed, the plan moves
    /// to the front and into its pair; let go, it moves back out — a new element both
    /// times, so the focus the press left behind would be on whatever took its old
    /// place, or on nothing. The id the focus is handed to is the chip's own, and stays
    /// the same wherever the chip is drawn. The browser's focus itself is harness-only:
    /// bUnit records the call, not where the focus lands.
    /// </summary>
    [Fact]
    public async Task A_plan_press_hands_the_focus_back_to_the_moved_chip()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;
        host.Context.JSInterop.SetupVoid("backlogFocusTagChip", _ => true);
        var pane = host.Render();

        IElement PlanChip() => pane.FindAll($"#tag-filter-strip {Chip}")
            .Single(chip => chip.TextContent.StartsWith("+roadmap-import", StringComparison.Ordinal));

        var id = PlanChip().Id;
        Assert.False(string.IsNullOrEmpty(id));

        PlanChip().Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(id, pane.Find("[data-testid='tag-filter-plan-pair']").FirstElementChild!.Id);
            Assert.Equal(id, host.Context.JSInterop.Invocations["backlogFocusTagChip"][^1].Arguments[0]);
        });

        PlanChip().Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='tag-filter-plan-pair']"));
            Assert.Equal(id, PlanChip().Id);
            Assert.Equal(2, host.Context.JSInterop.Invocations["backlogFocusTagChip"].Count);
            Assert.Equal(id, host.Context.JSInterop.Invocations["backlogFocusTagChip"][^1].Arguments[0]);
        });

        // A general tag moves nothing, so it asks for no focus — read once the press
        // has rendered, so the count is not read before a call could have been made.
        IElement SyncChip() => pane.FindAll($"#tag-filter-strip {Chip}")
            .Single(chip => chip.TextContent.StartsWith("#sync", StringComparison.Ordinal));

        SyncChip().Click();

        pane.WaitForAssertion(() => Assert.Equal("true", SyncChip().GetAttribute("aria-pressed")));
        Assert.Equal(2, host.Context.JSInterop.Invocations["backlogFocusTagChip"].Count);
    }

    /// <summary>No plan is in the plan group: pressed while a plan is, it lets go of
    /// that plan, which moves back out of its pair — and the focus is handed back to
    /// No plan, the chip the press was on.</summary>
    [Fact]
    public async Task A_no_plan_press_hands_the_focus_back_to_no_plan()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;
        host.Context.JSInterop.SetupVoid("backlogFocusTagChip", _ => true);
        host.State.ToggleTagFilter("+roadmap-import");
        var pane = host.Render();
        Assert.Single(pane.FindAll("[data-testid='tag-filter-plan-pair']"));

        IElement NoPlanChip() => pane.FindAll($"#tag-filter-strip {Chip}")
            .Single(chip => chip.TextContent.StartsWith("No plan", StringComparison.Ordinal));

        var id = NoPlanChip().Id;
        Assert.False(string.IsNullOrEmpty(id));

        NoPlanChip().Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='tag-filter-plan-pair']"));
            Assert.Equal("true", NoPlanChip().GetAttribute("aria-pressed"));
            Assert.Equal(id, Assert.Single(host.Context.JSInterop.Invocations["backlogFocusTagChip"]).Arguments[0]);
        });
    }

    /// <summary>The same in a backlog where nothing carries any tag at all, which is
    /// where the bar would otherwise have no group to put the chip in.</summary>
    [Fact]
    public async Task A_plan_shown_in_a_backlog_with_no_tags_stays_pressed()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Write the runbook\n`task` `!ready` `@platform`\n");
        await host.State.SelectAsync(null);

        host.State.ShowPlan("+e2e");

        Assert.Equal(["+e2e"], host.State.SelectedTags);
        Assert.Empty(host.State.FilteredRows);
        Assert.Contains(host.State.TagFilters, option => option.Value == "+e2e");
    }

    /// <summary>Held until the reader lets go of it — by pressing it, or by picking
    /// another plan — and then it leaves the bar like any chip with nothing under it.</summary>
    [Fact]
    public async Task A_shown_plan_nothing_carries_leaves_the_bar_once_the_reader_lets_go()
    {
        var (host, release, _, _, _) = await PlansAsync();
        using var _host = host;

        host.State.ShowPlan("+e2e");
        host.State.ToggleTagFilter("+e2e");

        Assert.Empty(host.State.SelectedTags);
        Assert.DoesNotContain(host.State.TagFilters, option => option.Value == "+e2e");

        host.State.ShowPlan("+e2e");
        host.State.ToggleTagFilter("+release-q4");

        Assert.Equal(["+release-q4"], host.State.SelectedTags);
        Assert.Equal([release], host.State.FilteredRows);
        Assert.DoesNotContain(host.State.TagFilters, option => option.Value == "+e2e");
    }

    /// <summary>Only a plan asked for is held. A plan chip the reader pressed is let go
    /// when its last entry drops it, as before — even after another plan was shown.</summary>
    [Fact]
    public async Task A_pressed_plan_whose_last_entry_drops_it_is_still_let_go()
    {
        var (host, release, _, _, _) = await PlansAsync();
        using var _host = host;

        host.State.ShowPlan("+e2e");
        host.State.ToggleTagFilter("+release-q4");

        await Retag(host, release, "# Ship it\n`task` `!ready` `@platform` `#sync`\n");

        Assert.Empty(host.State.SelectedTags);
        Assert.DoesNotContain(host.State.TagFilters, option => option.Value == "+release-q4");
    }

    // --- Every entry the roadmap gathers ---------------------------------------
    //
    // "Open in Tasks" lists the work the roadmap counted under the item, by the
    // roadmap's own rule (roadmap/domain.md#roadmap-item-gathering): the task the item
    // links, and every entry wearing its tag with or without the +. Repository plays no
    // part in that rule, so it plays none here.

    private sealed record Gathered(
        TasksPaneHost Host,
        EntryRow Sigil,
        EntryRow Bare,
        EntryRow Shouted,
        EntryRow Linked,
        EntryRow Elsewhere,
        EntryRow Brain,
        EntryRow Person,
        EntryRow Other);

    /// <summary>An item tagged <c>release-q4</c> and linked to one untagged task, with
    /// its work spread over two repositories and the Brain — and two entries it does
    /// not gather, one naming a person who spells the slug.</summary>
    private static async Task<Gathered> GatheredAsync()
    {
        var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs");
        var gathered = new Gathered(
            host,
            Sigil: await host.WriteEntryAsync("# Ship it +release-q4\n`task` `!ready` `@platform` `repo:backlog`\n"),
            Bare: await host.WriteEntryAsync("# Wire it\n`task` `!ready` `@platform` `#release-q4` `repo:backlog`\n"),
            Shouted: await host.WriteEntryAsync("# Test it +RELEASE-Q4\n`task` `!ready` `@platform` `repo:backlog`\n"),
            Linked: await host.WriteEntryAsync("# Plan it\n`task` `!ready` `@platform` `repo:backlog`\n"),
            Elsewhere: await host.WriteEntryAsync("# Document it +release-q4\n`task` `!ready` `@platform` `repo:docs`\n"),
            Brain: await host.WriteEntryAsync("# Think about it\n`task` `!ready` `@platform` `#release-q4`\n"),
            Person: await host.WriteEntryAsync("# Ask @release-q4\n`task` `!ready` `@platform` `repo:backlog`\n"),
            Other: await host.WriteEntryAsync("# Tidy it\n`task` `!ready` `@platform` `#other` `repo:backlog`\n"));
        await host.State.SelectAsync(null);

        return gathered;
    }

    [Fact]
    public async Task Showing_a_plan_lists_every_entry_the_roadmap_gathers_under_it()
    {
        var gathered = await GatheredAsync();
        using var host = gathered.Host;
        host.State.RestoreRepositoryScope(["backlog"]);

        host.State.ShowPlan("+release-q4", gathered.Linked.Id);

        Assert.Equal(
            new[] { gathered.Sigil, gathered.Bare, gathered.Shouted, gathered.Linked, gathered.Elsewhere, gathered.Brain }
                .Select(row => row.TaskId)
                .Order(StringComparer.Ordinal),
            host.State.FilteredRows.Select(row => row.TaskId).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Showing_a_plan_lists_no_entry_the_roadmap_does_not_gather()
    {
        var gathered = await GatheredAsync();
        using var host = gathered.Host;

        host.State.ShowPlan("+release-q4", gathered.Linked.Id);

        Assert.DoesNotContain(gathered.Person, host.State.FilteredRows);
        Assert.DoesNotContain(gathered.Other, host.State.FilteredRows);
    }

    /// <summary>Every other scope is one that can hide gathered work, so the plan asked
    /// for lets go of each of them — the treatment <see cref="TasksDesktopState.Reveal"/>
    /// gives a scope in the way of a row.</summary>
    [Fact]
    public async Task Showing_a_plan_lets_go_of_every_scope_that_could_hide_its_work()
    {
        var gathered = await GatheredAsync();
        using var host = gathered.Host;
        host.State.SetBrainFilter();
        host.State.SetMyDayFilter(new DateOnly(2026, 10, 15));
        host.State.SetReadyInPlanFilter(true);
        host.State.SetSourceFilter(TasksDesktopState.LocalSource);
        host.State.SetTypeFilter(EntryType.Idea);
        host.State.SetStatusFilter("done");

        host.State.ShowPlan("+release-q4", gathered.Linked.Id);

        Assert.Empty(host.State.SelectedRepositoryAliases);
        Assert.False(host.State.BrainInScope);
        Assert.Null(host.State.MyDayOn);
        Assert.False(host.State.ReadyInPlanOnly);
        Assert.Null(host.State.SelectedSource);
        Assert.Null(host.State.SelectedType);
        Assert.Equal(string.Empty, host.State.SelectedStatusFilterWire);
        Assert.Equal(6, host.State.FilteredRows.Count);
    }

    /// <summary>The held chip counts what the list under it lists: work wearing the bare
    /// slug and the linked task count as the + spelling does, so the chip does not read
    /// 0 over a list of the plan's work.</summary>
    [Fact]
    public async Task A_shown_plan_counts_every_entry_it_gathers_open_and_finished()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Wire it\n`task` `!ready` `@platform` `#release-q4`\n");
        var linked = await host.WriteEntryAsync("# Plan it\n`task` `!ready` `@platform`\n");
        await host.WriteEntryAsync("# Ship it\n`task` `!done` `completed:2026-09-22` `@platform` `#release-q4`\n");
        await host.WriteEntryAsync("# Tidy it\n`task` `!ready` `@platform` `#other`\n");
        await host.State.SelectAsync(null);

        host.State.ShowPlan("+release-q4", linked.Id);

        var chip = host.State.TagFilters[0];
        Assert.Equal("+release-q4", chip.Value);
        Assert.Equal((2, 1), (chip.OpenCount, chip.CompletedCount));
        Assert.True(host.State.IsTagSelected("+release-q4"));
    }

    /// <summary>The same where some of the plan's work wears the + spelling: that chip is
    /// the one held, and it counts the bare and linked work beside it.</summary>
    [Fact]
    public async Task A_shown_plan_worn_with_its_sigil_counts_the_bare_and_linked_work_too()
    {
        var gathered = await GatheredAsync();
        using var host = gathered.Host;

        host.State.ShowPlan("+release-q4", gathered.Linked.Id);

        var chip = host.State.TagFilters[0];
        Assert.Equal("+release-q4", chip.Value);
        Assert.Equal((6, 0), (chip.OpenCount, chip.CompletedCount));
    }

    /// <summary>Reveal asks the plan the question the list asks it, so a row the shown
    /// plan gathers is brought into view without letting go of the plan.</summary>
    [Fact]
    public async Task Revealing_a_row_the_shown_plan_gathers_keeps_the_plan()
    {
        var gathered = await GatheredAsync();
        using var host = gathered.Host;
        host.State.ShowPlan("+release-q4", gathered.Linked.Id);
        host.State.SetStatusFilter("done");

        Assert.True(host.State.Reveal(gathered.Bare));

        Assert.Equal("+release-q4", host.State.SelectedPlan);
        Assert.Contains(gathered.Bare, host.State.FilteredRows);
        Assert.Contains(gathered.Linked, host.State.FilteredRows);
    }

    [Fact]
    public async Task Revealing_a_row_the_shown_plan_does_not_gather_lets_go_of_it()
    {
        var gathered = await GatheredAsync();
        using var host = gathered.Host;
        host.State.ShowPlan("+release-q4", gathered.Linked.Id);

        Assert.True(host.State.Reveal(gathered.Other));

        Assert.Null(host.State.SelectedPlan);
        Assert.Contains(gathered.Other, host.State.FilteredRows);
    }

    /// <summary>The linked task is the shown plan's, not the chip's: once the reader lets
    /// go and presses the plan chip themselves, it lists what wears the tag, as any
    /// chip does.</summary>
    [Fact]
    public async Task Letting_go_of_a_shown_plan_lets_go_of_its_linked_task()
    {
        var gathered = await GatheredAsync();
        using var host = gathered.Host;
        host.State.ShowPlan("+release-q4", gathered.Linked.Id);

        host.State.ToggleTagFilter("+release-q4");
        host.State.ToggleTagFilter("+release-q4");

        Assert.DoesNotContain(gathered.Linked, host.State.FilteredRows);
        Assert.Contains(gathered.Sigil, host.State.FilteredRows);
    }

    /// <summary>Nothing to exclude while nobody plans, and nothing to show while
    /// everything is planned — the chip earns its place the way "Untagged" does.</summary>
    [Fact]
    public async Task No_plan_is_absent_unless_it_would_narrow_something()
    {
        var (host, _, _, _, _) = await FourAsync();
        using var _host = host;

        Assert.DoesNotContain(host.State.TagFilters, option => option.Value == TasksDesktopState.NoPlanTag);

        using var planned = await TasksPaneHost.CreateAsync();
        await planned.WriteEntryAsync("# Ship it +release-q4\n`task` `!ready` `@platform`\n");
        await planned.State.SelectAsync(null);

        Assert.DoesNotContain(planned.State.TagFilters, option => option.Value == TasksDesktopState.NoPlanTag);
    }

    /// <summary>The strip is one row wide and clips the tags that do not fit, so
    /// the toggle beside it is the way to every one of them: pressed, the group
    /// wraps onto as many rows as it needs. Whether it shows at all is the
    /// browser's to measure (components.js marks an overflowing strip); what is
    /// pinned here is the state and the hook the CSS hangs on.</summary>
    [Fact]
    public async Task The_more_toggle_opens_the_strip_onto_every_row()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;

        var pane = host.Render();
        var more = pane.Find("[data-testid='tag-filter-more']");

        Assert.Equal("false", more.GetAttribute("aria-expanded"));
        Assert.DoesNotContain("filter-group--tags--expanded", pane.Find("[aria-label='Filter by tag']").ClassName);

        await more.ClickAsync(new());

        Assert.Equal("true", pane.Find("[data-testid='tag-filter-more']").GetAttribute("aria-expanded"));
        Assert.Contains("filter-group--tags--expanded", pane.Find("[aria-label='Filter by tag']").ClassName);
        Assert.Equal(
            pane.Find("[aria-label='Filter by tag']").GetAttribute("id"),
            pane.Find("[data-testid='tag-filter-more']").GetAttribute("aria-controls"));
    }

    /// <summary>The strip and its toggle share a row of their own, last on the bar:
    /// the strip first, More or Fewer straight after it at the row's end, open or
    /// shut. The row is only a wrapper — the strip is still the group components.js
    /// measures, and More still its sibling, which the CSS that hides More and the
    /// focus hand-back both find it by.</summary>
    [Fact]
    public async Task The_strip_and_its_toggle_share_the_last_row_of_the_bar()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;

        var pane = host.Render();

        foreach (var open in new[] { false, true })
        {
            var row = pane.Find(".filter-bar > [data-testid='tag-filter-row']");
            Assert.Null(row.GetAttribute("role"));
            Assert.Equal(["tag-filter-strip", null], row.Children.Select(child => child.GetAttribute("id")));
            Assert.Equal("tag-filter-more", row.Children[1].GetAttribute("data-testid"));
            Assert.Equal(
                "tag-filter-row",
                pane.Find(".filter-bar").Children.Last(child => !child.ClassList.Contains("region-refresh")).GetAttribute("data-testid"));

            if (!open) await pane.Find("[data-testid='tag-filter-more']").ClickAsync(new());
        }

        Assert.Equal("Fewer", pane.Find("[data-testid='tag-filter-more']").TextContent.Trim());
    }

    /// <summary>The plan in view is something a reader pastes elsewhere — a session
    /// title, a commit, a chat — so while one is pressed the bar offers its tag,
    /// sigil and all, one press from the clipboard.</summary>
    [Fact]
    public async Task A_pressed_plan_can_be_copied_as_its_tag()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;
        host.Context.JSInterop.Setup<bool>("backlogClipboard.copy", _ => true).SetResult(true);

        var pane = host.Render();

        Assert.Empty(pane.FindAll("[data-testid='tag-filter-copy-plan']"));

        host.State.ToggleTagFilter("+release-q4");
        pane.Render();

        Assert.Equal("+release-q4", host.State.SelectedPlan);

        // Fused to the pressed chip: one pair in the strip, the chip first and the
        // copy straight after it, two sibling buttons rather than one inside the other,
        // and nothing left over beside the More toggle.
        var pair = Assert.Single(pane.FindAll("#tag-filter-strip > [data-testid='tag-filter-plan-pair']"));
        var parts = pair.Children;
        Assert.Equal(2, parts.Length);
        Assert.Equal("tag-filter-option", parts[0].GetAttribute("data-testid"));
        Assert.Equal("true", parts[0].GetAttribute("aria-pressed"));
        Assert.StartsWith("+release-q4", parts[0].TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal("tag-filter-copy-plan", parts[1].GetAttribute("data-testid"));
        Assert.Empty(parts[0].QuerySelectorAll("button"));
        var copy = pair.QuerySelector("button[data-testid='tag-filter-copy-plan-button']");
        Assert.NotNull(copy);
        Assert.Equal("Copy +release-q4", copy.GetAttribute("aria-label"));
        Assert.DoesNotContain("chip", copy.ClassList);
        Assert.Contains("sr-only", pane.Find("[data-testid='tag-filter-copy-plan-status']").ClassList);
        Assert.Empty(pane.FindAll("[data-testid='tag-filter-more'] ~ [data-testid='tag-filter-copy-plan']"));

        pane.Find("[data-testid='tag-filter-copy-plan-button']").Click();

        pane.WaitForAssertion(() => Assert.Single(host.Context.JSInterop.Invocations["backlogClipboard.copy"]));
        Assert.Equal("+release-q4", host.Context.JSInterop.Invocations["backlogClipboard.copy"][0].Arguments[0]);

        host.State.ToggleTagFilter("+release-q4");
        pane.Render();

        Assert.Empty(pane.FindAll("[data-testid='tag-filter-copy-plan']"));
        Assert.Empty(pane.FindAll("[data-testid='tag-filter-plan-pair']"));
    }

    /// <summary>The selection matches tags without regard to case, so a plan pressed
    /// in another casing is still the pressed chip, and the copy still joins it.</summary>
    [Fact]
    public async Task A_plan_selected_in_another_casing_still_pairs_its_copy_with_the_chip()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;

        host.State.ToggleTagFilter("+Release-Q4");
        var pane = host.Render();

        var pair = Assert.Single(pane.FindAll("#tag-filter-strip > [data-testid='tag-filter-plan-pair']"));
        Assert.Equal("true", pair.FirstElementChild!.GetAttribute("aria-pressed"));
        Assert.NotNull(pair.QuerySelector("[data-testid='tag-filter-copy-plan']"));
        Assert.Single(pane.FindAll("[data-testid='tag-filter-copy-plan']"));
    }

    /// <summary>"No plan" names no plan, and a general tag is not one: neither
    /// offers a copy.</summary>
    [Fact]
    public async Task No_plan_and_general_tags_offer_no_plan_to_copy()
    {
        var (host, _, _, _, _) = await PlansAsync();
        using var _host = host;

        host.State.ToggleTagFilter(TasksDesktopState.NoPlanTag);
        host.State.ToggleTagFilter("sync");

        Assert.Null(host.State.SelectedPlan);
        var pane = host.Render();
        Assert.Empty(pane.FindAll("[data-testid='tag-filter-copy-plan']"));
        // Neither pressed chip is wrapped: only a plan gets the pair.
        Assert.Empty(pane.FindAll("[data-testid='tag-filter-plan-pair']"));
        Assert.All(
            pane.FindAll("[data-testid='tag-filter-option'][aria-pressed='true']"),
            chip => Assert.Equal("tag-filter-strip", chip.ParentElement?.Id));
    }

    private static TagFilterOption Option(TasksPaneHost host, string value) =>
        host.State.TagFilters.Single(option => option.Value == value);

    /// <summary>Rewrites an entry the way the raw hatch does, and saves it.</summary>
    private static async Task Retag(TasksPaneHost host, EntryRow row, string text)
    {
        host.State.OnRawTextInput(row, text);
        await host.State.EndEditAsync(row);
        await host.State.SelectAsync(null);
    }
}
