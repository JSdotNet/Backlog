using Backlog.Modules.Work.Tasks.Domain;
using Backlog.UI.Components.Tasks;
using Microsoft.AspNetCore.Components.Web;
using Bunit;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// The pane's two halves: a list of entries and the open one beside it.
/// <para>
/// Almost every assertion here is about <c>RawText</c>, for the reason
/// <see cref="EntryScheduleControlsTests"/> gives about the scheduling rows — the
/// text <em>is</em> the entry, so a control that changed a field without changing
/// the text changed nothing that survives a save. What is new is where the controls
/// are: the list row completes and renames, and everything else is in the pane
/// beside it.
/// </para>
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class TasksDetailPaneTests
{
    private const string WithSteps =
        "# Ship the sync spike\n" +
        "`task` `*high` `!in-progress` `@backlog`\n\n" +
        "Notes on the parent.\n\n" +
        "## [ ] Wire up the store\n" +
        "How the store gets wired.\n\n" +
        "## Write the rows\n";

    private static string RowTestId(EntryRow row) => $"entry-list-{(row.Id ?? row.Key)}";

    // --- Selection ---------------------------------------------------------

    /// <summary>Pressing a row in the list opens it beside the list. The row does not
    /// decide that it is open — the pane hands it <c>SelectedId</c> — which is what
    /// makes "which entry is open" one answer rather than one per row.</summary>
    [Fact]
    public async Task Pressing_a_row_opens_it_in_the_detail_pane()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var first = await host.WriteEntryAsync("# Provision the box\n`task`\n");
        var second = await host.WriteEntryAsync("# Deploy it\n`task`\n");

        // Writing the second left it open, so pressing the first is a real move.
        Assert.Same(second, host.State.SelectedRow);

        var pane = host.Render();
        await pane.Find($"[data-testid='{RowTestId(first)}-open']").ClickAsync(new());

        Assert.Same(first, host.State.SelectedRow);

        // The open entry is the panel's heading, and the heading is the control that
        // retitles it — there is no pencil, so the title is its own target. That is
        // TaskPanel's decision rather than this pane's, which is the point of the
        // pane rendering the panel instead of a row of its own.
        Assert.Equal("Provision the box", pane.Find("[data-testid='entry-panel-title']").TextContent);

        await pane.Find("[data-testid='entry-panel-title']").ClickAsync(new());

        Assert.Equal(
            "Provision the box",
            pane.Find("[data-testid='entry-panel-rename']").GetAttribute("value"));
    }

    [Fact]
    public async Task The_close_button_leaves_the_pane_with_nothing_open()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Provision the box\n`task`\n");

        var pane = host.Render();
        await pane.Find("[data-testid='close-entry-button']").ClickAsync(new());

        Assert.Null(host.State.SelectedRow);
        Assert.Empty(pane.FindAll("[data-testid='entry-detail']"));
    }

    /// <summary>Selection follows the list. A filter that empties the list used to
    /// leave the pane beside it open on an entry that was no longer in it — a panel
    /// for "tes" standing next to "Nothing here yet." Filtered out is the same fact
    /// as deleted as far as this half of the split is concerned.</summary>
    [Fact]
    public async Task Filtering_the_open_entry_out_of_the_list_closes_the_pane()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Provision the box\n`task` `!draft`\n");
        await host.OpenAsync(row);

        var pane = host.Render();
        Assert.Single(pane.FindAll("[data-testid='entry-detail']"));

        host.State.SetStatusFilter("done");
        pane.Render();

        Assert.Empty(host.State.FilteredRows);
        Assert.Null(host.State.SelectedRow);
        Assert.Empty(pane.FindAll("[data-testid='entry-detail']"));

        // And the split collapses to the one column it now has something in.
        Assert.Contains("backlog-split--solo", pane.Find("[data-testid='backlog-split']").ClassList);
    }

    /// <summary>The entry that is still in view stays open, which is the other half
    /// of the same rule: closing the pane on every filter change would shut it on a
    /// reader who narrowed the list around the entry they were reading.</summary>
    [Fact]
    public async Task Filtering_leaves_an_entry_that_is_still_in_view_open()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Provision the box\n`task` `!draft`\n");
        var kept = await host.WriteEntryAsync("# Ship the spike\n`task` `!ready`\n");
        await host.OpenAsync(kept);

        var pane = host.Render();

        host.State.SetStatusFilter("ready");
        pane.Render();

        Assert.Same(kept, host.State.SelectedRow);
        Assert.Single(pane.FindAll("[data-testid='entry-detail']"));
    }

    /// <summary>Deleting the open entry closes the pane. A detail pane pointed at a
    /// deleted entry is a pane about nothing, and leaving the view to notice would be
    /// two answers to "what is selected".</summary>
    [Fact]
    public async Task Deleting_the_open_entry_closes_the_pane()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Provision the box\n`task`\n");

        var pane = host.Render();
        await pane.Find("[data-testid='delete-entry-button']").ClickAsync(new());

        Assert.Empty(host.State.Rows);
        Assert.Null(host.State.SelectedRow);
    }

    // --- The pane and a reload beside it -----------------------------------

    /// <summary>
    /// A write from elsewhere — an agent working through the MCP server while the
    /// person reads the entry — reloads the list, and the open entry is updated in
    /// place rather than taken down and drawn again.
    /// <para>
    /// A reload builds a new <c>EntryRow</c> for every entry. The body's editor is
    /// the same component across it, so what the person is typing is not thrown
    /// away and mounted again, which on screen is the open entry closing and
    /// opening again.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_reload_updates_the_open_entry_in_place()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(WithSteps);
        await host.OpenAsync(row);

        var pane = host.Render();
        var editor = BodyEditor(pane);

        await host.State.ReloadFromStoreAsync();
        pane.Render();

        Assert.NotSame(row, host.State.SelectedRow);
        Assert.Same(editor, BodyEditor(pane));
    }

    private static MarkdownEditor BodyEditor(IRenderedComponent<TasksPane> pane) =>
        pane.FindComponents<MarkdownEditor>().Single(editor => editor.Instance.TestId == "entry-body-editor").Instance;

    /// <summary>
    /// And typing in the markdown block: prose saves 750ms after the last
    /// keystroke, and a reload that lands once that save has is a reload like
    /// any other — the entry stays open.
    /// <para>
    /// The debounce is waited out rather than stood in for, because what is under
    /// test is the save nobody asked for — the one a reader gets by typing and then
    /// looking away.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Typing_in_the_markdown_block_leaves_the_entry_open_across_the_reloads_that_follow()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Just prose\n`task` `!ready`\n\nAll of it is a paragraph.\n");
        await host.OpenAsync(row);

        var pane = host.Render();

        // No steps, so the entry already opens on the block.
        await pane.Find("[data-testid='entry-body-editor'] textarea")
            .InputAsync(new() { Value = "Rewritten prose.\n\n## A step typed in\n" });

        // The saved sub-item count is written by the save and by nothing else, so
        // it is what says the debounce has actually landed rather than that the
        // text was typed.
        pane.WaitForAssertion(() => Assert.Equal(1, row.SubItemCount), TimeSpan.FromSeconds(5));

        await host.State.ReloadFromStoreAsync();
        await host.State.ReloadFromStoreAsync();
        pane.Render();

        var open = host.State.SelectedRow;
        Assert.NotNull(open);
        Assert.Equal("Just prose", open!.PreviewTitle);
        Assert.Single(pane.FindAll("[data-testid='entry-detail']"));
    }

    /// <summary>
    /// A write from elsewhere to the entry being typed in reaches the box itself,
    /// not only the row behind it.
    /// <para>
    /// The reported loss: an MCP <c>comment</c> landed while the reader was typing
    /// in this block, the reload that followed rebuilt the row with the comment in
    /// it, and the textarea went on showing the text from before — the new body had
    /// arrived as the textarea's content, which is only its default and which a box
    /// somebody has typed in never shows. The next keystroke reported the old text
    /// back and saved it over the comment. What is asserted is the <c>value</c> the
    /// box is given, because that is the one a browser puts on screen.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_comment_written_elsewhere_while_typing_in_the_markdown_block_reaches_the_box()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Commented on\n`task` `!ready`\n\nBase line.\n");
        await host.OpenAsync(row);

        var pane = host.Render();

        await pane.Find("[data-testid='entry-body-editor'] textarea")
            .InputAsync(new() { Value = "Base line. Typed words." });

        // The keystroke's own save has to land first: the comment is written on top
        // of it, the way the MCP server read the entry back before appending.
        await WaitUntilStoredAsync(host, row, text => text.Contains("Typed words.", StringComparison.Ordinal));

        await host.FromElsewhereAsync(async elsewhere =>
        {
            var same = elsewhere.Rows.Single(r => r.Id == row.Id);
            elsewhere.ChangeBody(same, EntryTextParser.Parse(same.RawText).Body + "\n\n2026-09-26: A comment.");
            await elsewhere.EndEditAsync(same);
        });

        await host.State.ReloadFromStoreAsync();

        pane.WaitForAssertion(() =>
        {
            var box = pane.Find("[data-testid='entry-body-editor'] textarea");
            Assert.Equal("Base line. Typed words.\n\n2026-09-26: A comment.", box.GetAttribute("value"));
        }, TimeSpan.FromSeconds(5));
    }

    private static async Task WaitUntilStoredAsync(TasksPaneHost host, EntryRow row, Func<string, bool> condition)
    {
        var stored = string.Empty;

        await Polling.WaitUntilAsync(
            async () =>
            {
                await host.FromElsewhereAsync(elsewhere =>
                {
                    stored = elsewhere.Rows.Single(r => r.Id == row.Id).RawText;
                    return Task.CompletedTask;
                });

                return condition(stored);
            },
            () => $"The debounced save never landed; the store holds: {stored}");
    }

    /// <summary>
    /// A reload builds a new <c>EntryRow</c> for every entry, so a selection held by
    /// object is emptied by every one of them. It is re-found by the id the list
    /// names the row with — the same id the picked set beside it has always used —
    /// so the entry stays open, as the instance the list is now drawing rather than
    /// the one it was drawing before.
    /// </summary>
    [Fact]
    public async Task A_reload_that_replaces_every_row_keeps_the_same_entry_open()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Provision the box\n`task` `!ready`\n");
        await host.OpenAsync(row);

        var openedId = row.Id;

        await host.WriteFromElsewhereAsync("# Written on the other machine\n`task` `!ready`\n");
        await host.State.ReloadFromStoreAsync();

        // The other machine's entry really did arrive, so this is a reload and not
        // a call that decided to do nothing.
        Assert.Equal(2, host.State.Rows.Count);

        var open = host.State.SelectedRow;
        Assert.NotNull(open);
        Assert.Equal(openedId, open!.Id);
        Assert.NotSame(row, open);
        Assert.Contains(host.State.FilteredRows, candidate => ReferenceEquals(candidate, open));
    }

    /// <summary>
    /// A reload that arrives while the raw hatch is open is owed, not dropped:
    /// nothing replaces the rows under the caret, and the moment the editor
    /// closes the other machine's entry is on screen without anybody asking
    /// again. This is what "the change lands once you are done" means.
    /// </summary>
    [Fact]
    public async Task A_reload_under_an_open_editor_waits_for_the_editor_to_close()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Provision the box\n`task` `!ready`\n");

        host.State.BeginEdit(row);

        await host.WriteFromElsewhereAsync("# Written on the other machine\n`task` `!ready`\n");
        await host.State.ReloadFromStoreAsync();

        Assert.Single(host.State.Rows);
        Assert.True(host.State.ReloadIsDeferred);

        await host.State.EndEditAsync(row);

        Assert.Equal(2, host.State.Rows.Count);
        Assert.False(host.State.ReloadIsDeferred);
    }

    // --- Where "New entry" sits --------------------------------------------

    /// <summary>
    /// The control that writes the next entry is above the Completed section, not
    /// under it.
    /// <para>
    /// It used to render after the whole list, and the list owns that section — so
    /// with anything finished in the backlog the button sat below a fold of work
    /// already done, which is the one place in the column where nothing new is ever
    /// going to appear. It reaches its place through a slot on the list rather than by
    /// the pane rebuilding the section itself.
    /// </para>
    /// </summary>
    [Fact]
    public async Task New_entry_sits_above_the_completed_section()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Finished already\n`task` `!done` `completed:2026-09-22`\n");
        await host.WriteEntryAsync("# Still going\n`task` `!in-progress`\n");

        var pane = host.Render();

        // Read off the rendered markup, because what is under test is order rather
        // than presence — the button was always present, and always in the wrong place.
        var markup = pane.Markup;
        var add = markup.IndexOf("new-entry-button", StringComparison.Ordinal);
        var completed = markup.IndexOf("entry-list-completed", StringComparison.Ordinal);

        Assert.True(add >= 0 && completed >= 0);
        Assert.True(add < completed, "The Completed section should come after the New entry button.");
    }

    /// <summary>With nothing in the list there is no list for the slot to be a slot
    /// in, and the control that writes the first entry is the one thing on this half
    /// that still has to be reachable.</summary>
    [Fact]
    public async Task New_entry_is_still_there_with_an_empty_list()
    {
        using var host = await TasksPaneHost.CreateAsync();

        var pane = host.Render();

        Assert.Single(pane.FindAll("[data-testid='empty-state']"));
        Assert.Single(pane.FindAll("[data-testid='new-entry-button']"));
    }

    // --- Completing --------------------------------------------------------

    /// <summary>The circle ticks the entry off and, from a status that is not
    /// yet an end state, moves it to Done in the same save
    /// (<c>.devbook/domain/work/domain.task.md#task</c>). Unticking clears the tick
    /// and nothing else: the entry goes back on the list still Done, because the
    /// work being over and the person being finished with it stay two facts in
    /// that direction.</summary>
    [Fact]
    public async Task The_circle_completes_the_entry_as_done_and_puts_it_back()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Ship it\n`task` `!in-progress`\n");

        var pane = host.Render();
        await pane.Find($"[data-testid='{RowTestId(row)}-check']").ClickAsync(new());

        Assert.True(row.IsPreviewCompleted);
        Assert.Equal(EntryStatus.Done, row.PreviewStatus);
        Assert.Equal(EntryStatus.Done, row.Status);
        Assert.Contains("`completed:", row.RawText, StringComparison.Ordinal);
        Assert.Contains("`!done`", row.RawText, StringComparison.Ordinal);

        // Unticking clears the tick and nothing else. Read from the completed
        // section, where the shared list moved it.
        pane.Render();
        await pane.Find("[data-testid='entry-list-completed-toggle']").ClickAsync(new());
        await pane.Find($"[data-testid='{RowTestId(row)}-check']").ClickAsync(new());

        Assert.False(row.IsPreviewCompleted);
        Assert.Equal(EntryStatus.Done, row.PreviewStatus);
        Assert.DoesNotContain("`completed:", row.RawText, StringComparison.Ordinal);
    }

    /// <summary>
    /// The circle ticks an entry from every open status, and each one lands on
    /// Done: a checkbox that does nothing is worse than none, and one that left
    /// "Draft" on a finished row would be the list contradicting itself.
    /// </summary>
    [Theory]
    [InlineData("draft")]
    [InlineData("ready")]
    [InlineData("in-progress")]
    public async Task The_circle_moves_an_open_status_to_done(string status)
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync($"# Ship it\n`task` `!{status}`\n");

        var pane = host.Render();
        await pane.Find($"[data-testid='{RowTestId(row)}-check']").ClickAsync(new());

        Assert.True(row.IsPreviewCompleted);
        Assert.Equal(EntryStatus.Done, row.PreviewStatus);
    }

    /// <summary>The other half of the split: reaching Done or Archived through
    /// the status selector does not tick the entry. It stays in the open list,
    /// unticked, reading Done — which is what lets the person look at finished
    /// work before ticking it off.</summary>
    [Theory]
    [InlineData(EntryStatus.Done)]
    [InlineData(EntryStatus.Archived)]
    public async Task An_end_state_status_does_not_tick_the_entry_or_move_it_under_completed(EntryStatus status)
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Ship it\n`task` `!in-progress`\n");

        var pane = host.Render();
        await host.State.ChangeStatusAsync(row, status);
        pane.Render();

        Assert.Equal(status, row.PreviewStatus);
        Assert.False(row.IsPreviewCompleted);
        Assert.Empty(pane.FindAll("[data-testid='entry-list-completed']"));
        Assert.NotNull(pane.Find($"[data-testid='{RowTestId(row)}-check']"));

        // And ticking it then moves it, with the status still what it was: an
        // end state is not moved back to Done, and Archived is past it.
        await pane.Find($"[data-testid='{RowTestId(row)}-check']").ClickAsync(new());
        pane.Render();

        Assert.True(row.IsPreviewCompleted);
        Assert.Equal(status, row.PreviewStatus);
        Assert.NotNull(pane.Find("[data-testid='entry-list-completed']"));
    }

    // --- Renaming ----------------------------------------------------------

    [Fact]
    public async Task Renaming_a_row_rewrites_the_title_line_and_nothing_else()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Ship it\n`task` `*high` `!draft`\n\nKeep this prose.\n");

        var pane = host.Render();
        await pane.Find($"[data-testid='{RowTestId(row)}-edit']").ClickAsync(new());
        await pane.Find($"[data-testid='{RowTestId(row)}-rename']").InputAsync(new() { Value = "Ship it properly" });
        await pane.Find($"[data-testid='{RowTestId(row)}-rename']").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal("Ship it properly", row.PreviewTitle);
        Assert.StartsWith("# Ship it properly\n", row.RawText, StringComparison.Ordinal);
        Assert.Contains("`*high`", row.RawText, StringComparison.Ordinal);
        Assert.Contains("Keep this prose.", row.RawText, StringComparison.Ordinal);
    }

    // --- Reordering --------------------------------------------------------

    /// <summary>
    /// A drop moves the row into the target's place, arithmetic and all.
    /// <para>
    /// The arithmetic has to match <c>TaskMove.ApplyTo</c> exactly, because the list
    /// previews a drop by applying that method to the rows it was handed. Anything
    /// else here would land the row somewhere the reader had not been shown, which is
    /// the one way a reorder can be wrong without looking wrong.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_row_dropped_on_another_takes_its_place()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var first = await host.WriteEntryAsync("# One\n`task`\n");
        var second = await host.WriteEntryAsync("# Two\n`task`\n");
        var third = await host.WriteEntryAsync("# Three\n`task`\n");

        Assert.Equal(["One", "Two", "Three"], host.State.Rows.Select(row => row.PreviewTitle));

        // Down the list: the moved row ends up after the target, which is what
        // ApplyTo produces and therefore what the preview showed.
        await host.State.MoveEntryAsync(first, third);
        Assert.Equal(["Two", "Three", "One"], host.State.Rows.Select(row => row.PreviewTitle));

        // Up the list: before the target.
        await host.State.MoveEntryAsync(first, second);
        Assert.Equal(["One", "Two", "Three"], host.State.Rows.Select(row => row.PreviewTitle));
    }

    /// <summary>
    /// Sorting by status re-ranks what the filters show — done, in progress,
    /// ready, then draft — among the slots those rows already held, so a row the
    /// filters hide keeps its place in the whole list.
    /// </summary>
    [Fact]
    public async Task Sorting_by_status_moves_only_the_visible_rows()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Draft one\n`task` `!draft` `#x`\n");
        await host.WriteEntryAsync("# Hidden\n`task` `!in_progress`\n");
        await host.WriteEntryAsync("# Ready one\n`task` `!ready` `#x`\n");
        await host.WriteEntryAsync("# Draft two\n`task` `!draft` `#x`\n");
        await host.WriteEntryAsync("# Started\n`task` `!in_progress` `#x`\n");

        host.State.ToggleTagFilter("x");
        Assert.True(host.State.CanSortVisibleByStatus);

        await host.State.SortVisibleByStatusAsync();

        Assert.Equal(
            ["Started", "Hidden", "Ready one", "Draft one", "Draft two"],
            host.State.Rows.Select(row => row.PreviewTitle));
        Assert.False(host.State.CanSortVisibleByStatus);

        // Persisted: a reload reads the same order back from the store.
        await host.State.ReloadFromStoreAsync();
        Assert.Equal(
            ["Started", "Hidden", "Ready one", "Draft one", "Draft two"],
            host.State.Rows.Select(row => row.PreviewTitle));
    }

    /// <summary>
    /// Done ranks first, above in progress: the finished work leads the list
    /// and archived work still trails it.
    /// </summary>
    [Fact]
    public async Task Sorting_by_status_puts_done_above_in_progress()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Started\n`task` `!in_progress`\n");
        await host.WriteEntryAsync("# Shelved\n`task` `!archived`\n");
        await host.WriteEntryAsync("# Finished\n`task` `!done`\n");
        await host.WriteEntryAsync("# Ready one\n`task` `!ready`\n");

        await host.State.SortVisibleByStatusAsync();

        Assert.Equal(
            ["Finished", "Started", "Ready one", "Shelved"],
            host.State.Rows.Select(row => row.PreviewTitle));
    }

    /// <summary>
    /// Sorting by status never puts a row above one it is waiting for: the
    /// predecessor is lifted to the rank of its most urgent dependent instead, so
    /// the chain stays together. A done predecessor is no longer waited for and
    /// sorts by its own status.
    /// </summary>
    [Fact]
    public async Task Sorting_by_status_keeps_a_row_below_what_it_waits_for()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Other ready\n`task` `!ready`\n");
        var draft = await host.WriteEntryAsync("# Draft first step\n`task` `!draft`\n");
        var finished = await host.WriteEntryAsync("# Finished step\n`task` `!done` `completed:2026-09-22`\n");
        await host.WriteEntryAsync($"# Waits on finished\n`task` `!ready` `after:{finished.Id!.Value}`\n");
        var started = await host.WriteEntryAsync($"# Started second step\n`task` `!in_progress` `after:{draft.Id!.Value}`\n");
        await host.WriteEntryAsync($"# Ready third step\n`task` `!ready` `after:{started.Id!.Value}`\n");

        Assert.True(host.State.CanSortVisibleByStatus);

        await host.State.SortVisibleByStatusAsync();

        Assert.Equal(
            ["Finished step", "Draft first step", "Started second step", "Other ready", "Waits on finished", "Ready third step"],
            host.State.Rows.Select(row => row.PreviewTitle));
        Assert.False(host.State.CanSortVisibleByStatus);
    }

    /// <summary>
    /// Within one status, a title that starts with a number sorts by it —
    /// numerically, so 10 follows 9 — ahead of the unnumbered rows, which keep
    /// their hand-made order. What a row waits for still comes first.
    /// </summary>
    [Fact]
    public async Task Sorting_by_status_orders_numbered_titles_within_a_status()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Unnumbered\n`task` `!ready`\n");
        await host.WriteEntryAsync("# 3D printer\n`task` `!draft`\n");
        var ten = await host.WriteEntryAsync("# 10 - Move\n`task` `!ready`\n");
        await host.WriteEntryAsync("# 9 - Land\n`task` `!ready`\n");
        await host.WriteEntryAsync("# 2. Decide\n`task` `!draft`\n");
        await host.WriteEntryAsync("# 1.2 - Sub step\n`task` `!ready`\n");
        await host.WriteEntryAsync($"# 3 - Waits on ten\n`task` `!ready` `after:{ten.Id!.Value}`\n");
        await host.WriteEntryAsync("# 1 Plain number\n`task` `!ready`\n");

        await host.State.SortVisibleByStatusAsync();

        Assert.Equal(
            ["1 Plain number", "1.2 - Sub step", "9 - Land", "10 - Move", "3 - Waits on ten", "Unnumbered", "2. Decide", "3D printer"],
            host.State.Rows.Select(row => row.PreviewTitle));
        Assert.False(host.State.CanSortVisibleByStatus);
    }

    /// <summary>Two rows that wait for each other can never be unblocked, so they follow the
    /// rest, the better-ranked one first.</summary>
    [Fact]
    public async Task Sorting_by_status_puts_rows_that_wait_for_each_other_after_the_rest()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var second = await host.WriteEntryAsync("# 2 - Second\n`task` `!ready`\n");
        var first = await host.WriteEntryAsync("# 1 - First\n`task` `!ready`\n");
        await host.WriteEntryAsync("# Free\n`task` `!draft`\n");
        second.RawText = $"# 2 - Second\n`task` `!ready` `after:{first.Id!.Value}`\n";
        first.RawText = $"# 1 - First\n`task` `!ready` `after:{second.Id!.Value}`\n";

        await host.State.SortVisibleByStatusAsync();

        Assert.Equal(["Free", "1 - First", "2 - Second"], host.State.Rows.Select(row => row.PreviewTitle));
    }

    [Fact]
    public async Task The_sort_button_reorders_the_list_and_disables_once_sorted()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Later\n`task` `!draft`\n");
        await host.WriteEntryAsync("# Now\n`task` `!in_progress`\n");

        var pane = host.Render();
        var button = pane.Find("[data-testid='sort-by-status']");
        Assert.False(button.HasAttribute("disabled"));

        await button.ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.Equal(["Now", "Later"], host.State.Rows.Select(row => row.PreviewTitle));
            Assert.True(pane.Find("[data-testid='sort-by-status']").HasAttribute("disabled"));
        });
    }

    // --- The body -----------------------------------------------------------

    /// <summary>
    /// The body is one markdown editor over the whole text — prose and <c>##</c>
    /// chapters together — with no tab strip, no steps list and no label above it,
    /// whatever <c>view:</c> token the line carries. The token is left on the line
    /// as written: it is inert, not dropped.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData(" `view:steps`")]
    [InlineData(" `view:notes`")]
    public async Task The_body_is_the_markdown_editor_alone(string viewToken)
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(
            "# Ship the sync spike\n" +
            $"`task` `*high` `!in-progress`{viewToken}\n\n" +
            "Notes on the parent.\n\n" +
            "## [ ] Wire up the store\n" +
            "How the store gets wired.\n");

        var pane = host.Render();

        var body = pane.Find(".entry-detail__body");
        var editor = Assert.Single(body.QuerySelectorAll("[data-testid='entry-body-editor']"));
        Assert.Contains("## [ ] Wire up the store", editor.QuerySelector("textarea")!.GetAttribute("value"), StringComparison.Ordinal);
        Assert.Empty(body.QuerySelectorAll("[role='tablist'], [role='tab'], [role='tabpanel'], label"));
        Assert.Empty(pane.FindAll(
            "[data-testid='entry-view-switch'], [data-testid='entry-view-steps'], [data-testid='entry-view-notes'], " +
            "[data-testid='entry-view-prose'], [data-testid='subitem-list']"));

        // The body's first element is the editor: nothing is drawn above it.
        Assert.Equal("entry-body-editor", body.FirstElementChild!.GetAttribute("data-testid"));

        Assert.Equal(viewToken.Trim(), System.Text.RegularExpressions.Regex.Match(row.RawText, "`view:[a-z]+`").Value);
    }

    /// <summary>
    /// The editor writes the whole body — prose and <c>##</c> chapters together.
    /// <para>
    /// The whole body rather than the prose in front of the first chapter, which is
    /// what this used to write. An editor scoped to the prose would silently
    /// discard a step typed into it, and a surface whose promise is "this is the
    /// markdown" must not be a surface that eats half of it.
    /// </para>
    /// <para>
    /// The title and the metadata line are not in it, and stay put: those have
    /// controls of their own above, and the raw hatch is where the line itself is
    /// edited.
    /// </para>
    /// </summary>
    [Fact]
    public async Task The_markdown_block_writes_the_whole_body_and_leaves_the_metadata_line_alone()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(WithSteps);

        var pane = host.Render();

        var editor = pane.Find("[data-testid='entry-body-editor'] textarea");
        Assert.Contains("Notes on the parent.", editor.GetAttribute("value"), StringComparison.Ordinal);
        Assert.Contains("## [ ] Wire up the store", editor.GetAttribute("value"), StringComparison.Ordinal);

        await editor.InputAsync(new() { Value = "Rewritten prose.\n\n## Only step now\n" });

        Assert.Contains("Rewritten prose.", row.RawText, StringComparison.Ordinal);
        Assert.DoesNotContain("Notes on the parent.", row.RawText, StringComparison.Ordinal);
        Assert.Single(row.PreviewSubItems);

        // The title line and its metadata survived a rewrite of everything under them.
        Assert.Contains("# Ship the sync spike", row.RawText, StringComparison.Ordinal);
        Assert.Contains("`*high`", row.RawText, StringComparison.Ordinal);
    }

    /// <summary>Opening an entry writes nothing down. A <c>view:</c> default written
    /// into the text would be a preference nobody expressed, and it would have to be
    /// unwritten from every entry.</summary>
    [Fact]
    public async Task An_entry_with_no_steps_opens_on_the_markdown_and_is_given_no_token()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Just prose\n`task`\n\nAll of it is a paragraph.\n");

        var pane = host.Render();

        Assert.Null(row.PreviewView);
        Assert.DoesNotContain("view:", row.RawText, StringComparison.Ordinal);
        Assert.Single(pane.FindAll("[data-testid='entry-body-editor']"));
    }

    // --- What the selectors and the tags still reach -----------------------

    /// <summary>Type, priority, repository, status and the tags editor all moved into
    /// the pane, and all five still edit the open entry. They were existing capability
    /// and the move was not allowed to lose any of them.</summary>
    [Fact]
    public async Task Every_selector_and_the_tag_editor_still_edit_the_open_entry()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog");
        var row = await host.WriteEntryAsync("# Ship it\n`task` `*medium` `!draft` `repo:backlog`\n");

        var pane = host.Render();

        await pane.Find("[data-testid='type-badge'] select").ChangeAsync(new() { Value = nameof(EntryType.Prompt) });
        Assert.Contains("`prompt`", row.RawText, StringComparison.Ordinal);

        // Priority is a row in the Ranking group now rather than a badge on this
        // strip, so setting it is press-the-row-then-pick — the same two steps as
        // a repeat.
        await pane.Find("[data-testid='entry-action-priority-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-priority-select'] select").ChangeAsync(new() { Value = nameof(Priority.High) });
        Assert.Contains("`*high`", row.RawText, StringComparison.Ordinal);

        await pane.Find("[data-testid='status-badge'] select").ChangeAsync(new() { Value = nameof(EntryStatus.Ready) });
        Assert.Contains("`!ready`", row.RawText, StringComparison.Ordinal);

        // The tags are chips and a field to type the next one into — TagMultiSelect
        // with AllowCreate, because a tag is whatever somebody typed. Typing and
        // pressing Enter is what the old space-separated line was; what is new is
        // that the tags already on the entry are chips beside the field rather than
        // more text inside it.
        await AddTagAsync(pane, "sync");
        await AddTagAsync(pane, "desktop");

        Assert.Contains("`#sync`", row.RawText, StringComparison.Ordinal);
        Assert.Contains("`#desktop`", row.RawText, StringComparison.Ordinal);

        // And taking one off is the chip's ✕, not editing a string back down.
        await pane.Find("[data-testid='entry-tags-input'] .tag-chip__remove").ClickAsync(new());

        Assert.DoesNotContain("`#sync`", row.RawText, StringComparison.Ordinal);
        Assert.Contains("`#desktop`", row.RawText, StringComparison.Ordinal);

        Assert.Single(pane.FindAll("[data-testid='repo-badge']"));
    }

    /// <summary>
    /// A person added through the picker is written on to the title, which is the
    /// one place the grammar reads a person tag from — and so the one place a save
    /// can keep it. It used to be dropped: the meta-line writer skipped <c>@</c> tags,
    /// correctly, and nothing else took them, so the chip appeared and the text did
    /// not change.
    /// <para>
    /// Three things have to hold for the tag to have landed: the raw text carries it
    /// on the title, the picker keeps showing it as a chip after the save — which is
    /// what proves the picker reads the title and not the metadata line alone — and
    /// the row draws it as a person chip.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_person_added_through_the_picker_lands_on_the_title()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Ship it\n`task` `#sync`\n");

        var pane = host.Render();

        await AddTagAsync(pane, "@Bob");

        Assert.StartsWith("# Ship it @bob\n", row.RawText, StringComparison.Ordinal);
        Assert.Contains("`#sync`", row.RawText, StringComparison.Ordinal);
        Assert.DoesNotContain("@bob`", row.RawText, StringComparison.Ordinal);

        Assert.Equal(
            ["sync", "@bob"],
            pane.FindAll("[data-testid='entry-tags-input'] .tag-select__chip .tag-chip__label").Select(chip => chip.TextContent));

        var onTheRow = pane.Find($"[data-testid='{RowTestId(row)}'] .task-item__title-tag");
        Assert.Contains("tag-chip--person", onTheRow.ClassList);
        Assert.Equal("@bob", onTheRow.TextContent.Trim());
    }

    /// <summary>The other direction: dropping the person's chip takes the tag off the
    /// title and leaves the prose around it — and the metadata line — where they were.</summary>
    [Fact]
    public async Task Dropping_a_persons_chip_takes_the_tag_off_the_title()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Ship it @bob today\n`task` `#sync`\n");

        var pane = host.Render();

        // The person's chip is the second one: the metadata line's tags come first.
        await pane.FindAll("[data-testid='entry-tags-input'] .tag-chip__remove")[1].ClickAsync(new());

        Assert.StartsWith("# Ship it today\n", row.RawText, StringComparison.Ordinal);
        Assert.Contains("`#sync`", row.RawText, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll($"[data-testid='{RowTestId(row)}'] .task-item__title-tag"));
    }

    /// <summary>
    /// A tag the body's prose mentions is not a chip, so the picker never offers a
    /// removal the next save would undo. It used to be one: the save wrote the
    /// stored tag set — body tags included — back on to the metadata line, so
    /// <c>#number</c> in a sentence turned into a <c>`#number`</c> token, and taking
    /// the chip off was put straight back because the body still said it.
    /// </summary>
    [Fact]
    public async Task A_tag_the_body_mentions_is_not_a_chip_the_save_puts_back()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(
            "# Add the GitHub issues connector\n"
            + "`prompt` `*medium` `+external-task-connectors` `#number`\n\n"
            + "Built: the #number display key.\n");

        var pane = host.Render();

        Assert.DoesNotContain("`#number`", row.RawText, StringComparison.Ordinal);
        Assert.Contains("the #number display key", row.RawText, StringComparison.Ordinal);
        Assert.Equal(
            ["+external-task-connectors"],
            pane.FindAll("[data-testid='entry-tags-input'] .tag-select__chip .tag-chip__label").Select(chip => chip.TextContent));

        await pane.Find("[data-testid='entry-tags-input'] .tag-chip__remove").ClickAsync(new());

        Assert.DoesNotContain("`+external-task-connectors`", row.RawText, StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("[data-testid='entry-tags-input'] .tag-select__chip"));
    }

    /// <summary>Types a tag into the picker and commits it, which is the gesture the
    /// picker calls "create": the popup opens on input, the new tag is the active
    /// option when nothing else matches, and Enter takes it. Each gesture finds the field
    /// and dispatches to it in one turn of the renderer, per <see cref="RaceSafeTestHelpers"/>:
    /// the pane's save of the previous edit can still redraw the field under a new handler id.</summary>
    private static async Task AddTagAsync(IRenderedComponent<TasksPane> pane, string tag)
    {
        const string field = "[data-testid='entry-tags-input'] input";
        await pane.InputAsync(field, tag);
        await pane.InvokeAsync(() => pane.Find(field).KeyDownAsync(new KeyboardEventArgs { Key = "Enter" }));
    }

    // --- What is deliberately absent --------------------------------------

    /// <summary>
    /// The one control the To Do layout has and this pane does not: the star.
    /// <para>
    /// <c>TaskRow.Important</c> exists and a backlog entry has no importance field,
    /// so whatever would set it is a decision the product has not made. A control
    /// here would be inventing domain state — the flag would go nowhere and the
    /// reader would think they had said something.
    /// </para>
    /// <para>
    /// Attachments used to be listed beside it for the same reason and are not any
    /// more: the entry carries one now, written on the metadata line as
    /// <c>files:</c>, so the row has somewhere to put what it is handed. Which is
    /// the rule these assertions are really about — the pane offers a control when
    /// the model can hold the answer, and not before.
    /// </para>
    /// </summary>
    [Fact]
    public async Task The_star_is_not_offered_because_nothing_could_hold_it()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync(WithSteps);

        var pane = host.Render();

        Assert.Empty(pane.FindAll("[data-testid='entry-action-important']"));

        // Nothing sets Important either, so no row can be wearing the star.
        Assert.Empty(pane.FindAll(".task-item__detail--important"));
    }

    /// <summary>
    /// Attaching a place, and detaching it again.
    /// <para>
    /// One row and one path, which is the whole of the model: what is attached is a
    /// folder or an archive, so the row says which and what it is called. The ✕ and
    /// an emptied field are the same gesture, because an unset field carries no
    /// token rather than an empty one.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_folder_can_be_attached_to_an_entry_and_taken_off_again()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Review the panel\n`task`\n");

        var pane = host.Render();

        // Nothing attached: the row says what it would do rather than what it is.
        Assert.Contains(
            "Attach a folder or zip",
            pane.Find("[data-testid='entry-action-files-set']").TextContent,
            StringComparison.Ordinal);
        Assert.Empty(pane.FindAll("[data-testid='entry-action-files-clear']"));

        await pane.Find("[data-testid='entry-action-files-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-files-input']")
            .ChangeAsync(new() { Value = "D:/reviews/panel-review" });

        Assert.Contains("`files:D:/reviews/panel-review`", row.RawText, StringComparison.Ordinal);

        // The row names the place rather than reciting the path to it, and calls it
        // what it is.
        var set = pane.Find("[data-testid='entry-action-files-set']").TextContent;
        Assert.Contains("Folder", set, StringComparison.Ordinal);
        Assert.Contains("panel-review", set, StringComparison.Ordinal);

        await pane.Find("[data-testid='entry-action-files-clear']").ClickAsync(new());

        Assert.DoesNotContain("files:", row.RawText, StringComparison.Ordinal);
    }

    /// <summary>A zip is an archive and reads as one, because "Folder" over a file
    /// is a word the row would be keeping untrue.</summary>
    [Fact]
    public async Task A_zip_reads_as_an_archive_rather_than_as_a_folder()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Review the panel\n`task` `files:D:/reviews/panel.zip`\n");

        var pane = host.Render();
        var set = pane.Find("[data-testid='entry-action-files-set']").TextContent;

        Assert.Contains("Archive", set, StringComparison.Ordinal);
        Assert.Contains("panel.zip", set, StringComparison.Ordinal);
        Assert.DoesNotContain("Folder", set, StringComparison.Ordinal);
    }

    // --- Where the status is -----------------------------------------------

    /// <summary>
    /// The status is on the panel's heading line and on the row in the list, and it
    /// is the same fact and the same control in both places.
    /// <para>
    /// It used to be a badge in the classification strip below the heading, which
    /// made a reader who opened a row look for it in a second place — and it is the
    /// one thing in that strip that is a state rather than something the entry is
    /// filed under. The row had no status at all, so the column could not be
    /// scanned for what was in progress without opening entries one at a time.
    /// </para>
    /// <para>
    /// The row's copy is a picker now rather than the read-only badge it started as,
    /// which is what makes this a pair of controls over one fact instead of a
    /// control and a rumour of it. It reads from the same entry either way, so a
    /// write on the heading line has to land on it — that is the assertion at the
    /// end, and it is the one that would catch the row being drawn from a snapshot
    /// of its own.
    /// </para>
    /// </summary>
    [Fact]
    public async Task The_status_reads_on_the_heading_line_and_on_the_row()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Ship it\n`task` `!in-progress`\n");

        var pane = host.Render();

        // On the heading line, as the panel's status slot rather than in Filing.
        var header = pane.Find("[data-testid='entry-panel'] .task-panel__header");
        Assert.NotNull(header.QuerySelector("[data-testid='status-badge']"));
        Assert.Null(pane.Find(".task-panel__filing").QuerySelector("[data-testid='status-badge']"));

        // And on the row, as the picker at the end of it. Not the badge that used to
        // be beside the title: TasksRowPickersTests pins its absence, because a
        // word the reader cannot act on beside a control that says the same word is
        // the row telling them twice.
        var picker = pane.Find($"[data-testid='{RowTestId(row)}']").QuerySelector("[data-testid='row-status-badge'] select");
        Assert.NotNull(picker);
        Assert.Equal(nameof(EntryStatus.InProgress), picker.GetAttribute("value"));

        // Still editable from the heading line, and the write still goes to the text.
        await pane.Find("[data-testid='status-badge'] select").ChangeAsync(new() { Value = nameof(EntryStatus.Ready) });

        Assert.Contains("`!ready`", row.RawText, StringComparison.Ordinal);
        Assert.Equal(
            nameof(EntryStatus.Ready),
            pane.Find($"[data-testid='{RowTestId(row)}']")
                .QuerySelector("[data-testid='row-status-badge'] select")!
                .GetAttribute("value"));
    }

    /// <summary>The detail pane's groups carry no visible caption — the layout does
    /// that work — but each one is still named for a reader who cannot see the
    /// layout.</summary>
    [Fact]
    public async Task The_action_groups_are_named_without_drawing_a_caption()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Ship it\n`task`\n");

        var pane = host.Render();

        foreach (var testId in new[] { "entry-schedule-scheduling", "entry-schedule-ranking", "entry-schedule-attachments", "entry-schedule-dependencies" })
        {
            var group = pane.Find($"[data-testid='{testId}']");
            var caption = group.QuerySelector(".task-action-group__caption");

            Assert.NotNull(caption);
            Assert.Contains("sr-only", caption!.ClassList);
            Assert.Equal(caption.Id, group.GetAttribute("aria-labelledby"));
            Assert.False(string.IsNullOrWhiteSpace(caption.TextContent));
        }
    }

    /// <summary>What the entry waits on is under the columns rather than in one of
    /// them. Its value is a list of other entries where every other row's is a word,
    /// and a column is about sixteen rem wide: in one the picker's chips wrapped one
    /// per line and the row read as a paragraph. Width is the whole reason, not
    /// balance — taking it out of the columns is taking it out of their balancing
    /// too, which leaves Scheduling and the Ranking/Attachments column three rows
    /// each and level.</summary>
    [Fact]
    public async Task Waiting_for_sits_below_the_columns_across_the_whole_pane()
    {
        using var host = await TasksPaneHost.CreateAsync();
        await host.WriteEntryAsync("# Ship it\n`task`\n");

        var pane = host.Render();
        var schedule = pane.Find("[data-testid='entry-schedule']");

        Assert.Equal(
            ["task-action-pane__lead", "task-action-pane__columns", "task-action-pane__trailing"],
            schedule.Children.Select(child => child.ClassName));

        // The three that balance into two columns, and nothing else.
        Assert.Equal(
            ["entry-schedule-scheduling", "entry-schedule-ranking", "entry-schedule-attachments"],
            schedule.QuerySelector(".task-action-pane__columns")!
                .Children.Select(child => child.GetAttribute("data-testid")));

        // Under them, the groups whose value is a list: what the entry waits on,
        // who it waits on outside the backlog, the area it is filed under, the
        // Devbook chapters it points at, and the days it has hours planned on.
        Assert.Equal(
            ["entry-schedule-dependencies", "entry-schedule-waiting", "entry-schedule-area", "entry-schedule-devbook", "entry-planned-hours"],
            schedule.QuerySelector(".task-action-pane__trailing")!
                .Children.Select(child => child.GetAttribute("data-testid")));
    }

    /// <summary>"Waiting for" and "Create follow-up" are the two ends of one
    /// relationship — one reads the chain backwards, the other writes it forwards —
    /// so they share a row inside "Dependencies" rather than stacking, with "Mark
    /// as blocked" beside them so the group costs one line of the panel. The picker
    /// "Waiting for" opens needs the full width for its chips, so it stays outside
    /// the row that holds the actions.</summary>
    [Fact]
    public async Task Waiting_for_follow_up_and_blocked_share_a_row_and_the_picker_sits_outside_it()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Ship it\n`task`\n");
        await host.OpenAsync(row);

        var pane = host.Render();
        var group = pane.Find("[data-testid='entry-schedule-dependencies']");

        var chainRow = group.QuerySelector(".entry-doc__schedule-chain");
        Assert.NotNull(chainRow);
        Assert.NotEqual(group, chainRow);

        Assert.Equal(
            ["entry-action-depends", "entry-action-followup", "entry-action-blocked"],
            chainRow!.Children.Select(child => child.GetAttribute("data-testid")));

        await pane.Find("[data-testid='entry-action-depends-set']").ClickAsync(new());
        group = pane.Find("[data-testid='entry-schedule-dependencies']");
        chainRow = group.QuerySelector(".entry-doc__schedule-chain");

        Assert.Null(chainRow!.QuerySelector("[data-testid='entry-depends-select']"));
        Assert.NotNull(group.QuerySelector("[data-testid='entry-depends-select']"));
    }

    // --- Cross-repository dependencies --------------------------------------

    /// <summary>The regression this guards: an entry that waits on one filed
    /// under a different repository must still read the true state of that wait
    /// once the repository filter has scoped it out of view.
    /// <para>
    /// Before <c>TaskListView.Universe</c> existed, the entry list's dependency
    /// lookup was built from the same <c>FilteredRows</c> it draws rows from —
    /// so scoping the list to one repository made every dependency filed under
    /// another one indistinguishable from an id naming nothing at all: Blocked,
    /// shown by its raw id, no matter how finished the entry behind it actually
    /// was. The row list itself stays repo-scoped; only the lookup a dependency
    /// resolves against had to widen.
    /// </para>
    /// </summary>
    [Fact]
    public async Task A_dependency_in_another_repository_still_resolves_under_a_repository_filter()
    {
        using var host = await TasksPaneHost.CreateAsync(
            "repox = JSdotNet/RepoX",
            "repoy = JSdotNet/RepoY");

        var acrossRepo = await host.WriteEntryAsync("# Ship the library\n`task` `!done` `completed:2026-09-22` `repo:repoy`\n");
        var scoped = await host.WriteEntryAsync(
            $"# Ship the app\n`task` `repo:repox` `after:{acrossRepo.Id!.Value}`\n");

        host.State.SetRepositoryFilter("repox");

        var pane = host.Render();

        // The filter really did narrow the list — the entry it depends on is
        // out of view, which is the precondition the bug needed to reproduce.
        Assert.Contains(scoped, host.State.FilteredRows);
        Assert.DoesNotContain(acrossRepo, host.State.FilteredRows);

        var row = pane.Find($"[data-testid='{RowTestId(scoped)}']");

        // Ready, not Blocked: the dependency is done, and that fact does not
        // stop being true because the row that records it scrolled out of the
        // filtered view.
        Assert.Empty(row.QuerySelectorAll(".task-item__detail--blocked"));
        Assert.Contains("task-item--next", row.ClassList);
    }

    // --- Escape in the title -----------------------------------------------
    //
    // The pane's own Escape closes things, so a field in it that consumes Escape
    // sits under a handler that means something else entirely. One keystroke used
    // to take two decisions: the field abandoned its text and the pane it was in
    // closed on top of it.

    /// <summary>
    /// Escape in the entry's own title abandons the title and nothing else.
    /// <para>
    /// The heading contains the key while its field is open —
    /// <c>TaskPanel.OnRenameKeyAsync</c> for the decision. Closing the field is
    /// not what contains it, since an event's path is fixed before the first
    /// handler runs, and the proof of the boundary is
    /// <c>TaskPanelTests.Escape_in_the_headings_field_stops_at_the_heading</c>:
    /// a host that counts keys, which the pane cannot be. What this one adds is
    /// that the pane in front of a reader is the one that stays open.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Escape_in_the_entrys_title_abandons_only_the_title()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync(WithSteps);

        var pane = host.Render();
        await pane.Find("[data-testid='entry-panel-title']").ClickAsync(new());

        var field = pane.Find("[data-testid='entry-panel-rename']");

        await field.InputAsync(new() { Value = "Abandoned" });
        await field.KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        Assert.Contains("# Ship the sync spike", row.RawText, StringComparison.Ordinal);
        Assert.Same(row, host.State.SelectedRow);
        Assert.NotEmpty(pane.FindAll("[data-testid='entry-detail']"));
    }

    // --- Created -----------------------------------------------------------

    /// <summary>
    /// The pane says when the entry was created, and says it in the footer.
    /// <para>
    /// Not a <c>RawText</c> assertion for once, and deliberately: the stamp is
    /// the one fact on this pane that is <em>not</em> in the text. It is a column
    /// the aggregate writes at birth, so there is no token to type and nothing a
    /// reader can change — which is why it is a <c>time</c> element rather than a
    /// <c>TaskAction</c> row, and why it stands with close and delete, the other
    /// things about the entry as a whole. The machine-readable attribute is
    /// asserted against the row's own stamp rather than a literal, because the
    /// module stamps with the clock and the words are culture-formatted.
    /// </para>
    /// </summary>
    [Fact]
    public async Task The_pane_says_when_the_entry_was_created()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Provision the box\n`task`\n");

        var pane = host.Render();
        var created = pane.Find("[data-testid='entry-created']");

        Assert.NotNull(row.CreatedAt);
        Assert.Equal(row.CreatedAt.Value.ToString("o"), created.GetAttribute("datetime"));
        Assert.StartsWith("Created ", created.TextContent.Trim(), StringComparison.Ordinal);
        Assert.NotNull(created.Closest(".entry-detail__footer"));
    }

    /// <summary>Editing the entry does not move the stamp. A rename restamps
    /// <c>UpdatedAt</c> and rewrites the text; the creation time is neither, so
    /// the pane still says what it said before the edit.</summary>
    [Fact]
    public async Task Editing_the_entry_leaves_the_creation_stamp_where_it_was()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Provision the box\n`task`\n");
        var before = row.CreatedAt;

        var pane = host.Render();
        await pane.Find("[data-testid='entry-panel-title']").ClickAsync(new());
        var field = pane.Find("[data-testid='entry-panel-rename']");
        await field.InputAsync(new() { Value = "Provision the new box" });
        await field.KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        pane.WaitForAssertion(() =>
            Assert.Contains("# Provision the new box", row.RawText, StringComparison.Ordinal));

        Assert.Equal(before, row.CreatedAt);
        Assert.Equal(
            before!.Value.ToString("o"),
            pane.Find("[data-testid='entry-created']").GetAttribute("datetime"));
    }

    /// <summary>A row that has never been saved has no stamp to show: the module
    /// stamps on the first save, and a pane that printed the clock for an unsaved
    /// row would be inventing the fact it is about to record.</summary>
    [Fact]
    public async Task An_unsaved_entry_shows_no_creation_stamp()
    {
        using var host = await TasksPaneHost.CreateAsync();
        host.State.NewRow();
        var row = host.State.Rows[^1];
        await host.OpenAsync(row);

        var pane = host.Render();

        Assert.False(row.IsPersisted);
        Assert.NotEmpty(pane.FindAll("[data-testid='entry-detail']"));
        Assert.Empty(pane.FindAll("[data-testid='entry-created']"));
    }
}
