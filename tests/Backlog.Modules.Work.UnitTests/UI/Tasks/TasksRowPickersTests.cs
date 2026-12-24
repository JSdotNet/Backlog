using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Web;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// The two pickers a backlog row carries: which repository it is filed against and
/// where it has got to.
/// <para>
/// Both facts were already on the row before this — the repository as a colour
/// stripe down its leading edge, the status as a read-only badge beside the title —
/// and neither could be changed without opening the entry. Filing a row and moving
/// it along are the two edits a reader makes while scanning a column, and a column
/// that made them both a two-step round trip through the panel was a column you read
/// rather than one you triage in.
/// </para>
/// <para>
/// The pickers live in the row's action slot, at the end of the row, because the
/// status badge they replace was drawn <em>inside</em> the row's own button and a
/// <c>select</c> cannot nest in a button. That the slot also stops clicks and
/// mousedowns is the second half of why it is the right place: changing a status is
/// not opening the entry.
/// </para>
/// </summary>
public class TasksRowPickersTests
{
    private static string RowTestId(EntryRow row) => $"entry-list-{(row.Id ?? row.Key)}";

    private static IElement Row(IRenderedComponent<TasksPane> pane, EntryRow row) =>
        pane.Find($"[data-testid='{RowTestId(row)}']");

    private static (string Glyph, string Title) Kind(IRenderedComponent<TasksPane> pane, EntryRow row)
    {
        var kind = Row(pane, row).QuerySelector(".task-item__detail--kind")
            ?? throw new InvalidOperationException($"The row for '{row.PreviewTitle}' says nothing about its type.");
        return (kind.QuerySelector(".task-item__glyph")?.TextContent ?? string.Empty, kind.GetAttribute("title") ?? string.Empty);
    }

    private static IElement Picker(IRenderedComponent<TasksPane> pane, EntryRow row, string testId) =>
        Row(pane, row).QuerySelector($"[data-testid='{testId}'] select")
            ?? throw new InvalidOperationException($"The row for '{row.PreviewTitle}' has no {testId}.");

    [Fact]
    public async Task ARowCarriesBothPickersShowingWhereTheEntryStands()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs");
        var row = await host.WriteEntryAsync("# Provision the box\n`task` `repo:docs` `!in-progress`\n");

        var pane = host.Render();

        // Preselected, not merely present. A picker that opens on the first option
        // is a control that misreports the row until somebody touches it.
        Assert.Equal("docs", Picker(pane, row, "row-repo-badge").GetAttribute("value"));
        Assert.Equal(nameof(EntryStatus.InProgress), Picker(pane, row, "row-status-badge").GetAttribute("value"));
    }

    [Fact]
    public async Task ARowSaysWhatTheEntryWasFiledAs()
    {
        // Not a picker, and the one fact here the reader could not get from the
        // row before: a prompt and a task looked the same until opened. A mark per
        // type on the metadata line, with the panel's own word for the type behind
        // it for the tooltip and the screen reader.
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog");
        var prompt = await host.WriteEntryAsync("# Write the ADR\n`prompt`\n");
        var task = await host.WriteEntryAsync("# Provision the box\n`task`\n");
        var idea = await host.WriteEntryAsync("# A kiosk mode\n`idea`\n");
        var test = await host.WriteEntryAsync("# Try the export by hand\n`test`\n");

        var pane = host.Render();

        Assert.Equal(("✨", "Type: prompt"), Kind(pane, prompt));
        Assert.Equal(("📋", "Type: task"), Kind(pane, task));
        Assert.Equal(("💡", "Type: idea"), Kind(pane, idea));
        Assert.Equal(("🧪", "Type: test"), Kind(pane, test));
    }

    [Fact]
    public async Task TheMarkIsFirstOnTheLineWhateverElseTheRowSays()
    {
        // A mark is only a mark if it is always in the same place. The wait a
        // blocked row leads with, the area, the step count: all of it lines up
        // behind the glyph, so a column can be scanned for the prompts.
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog");
        await host.WriteEntryAsync("# Gather the sources\n`prompt` `id:gather`\n");
        var blocked = await host.WriteEntryAsync("# Write the ADR\n`prompt` `@docs` `after:gather`\n\n## [ ] Draft it\n");

        var pane = host.Render();

        var details = Row(pane, blocked).QuerySelectorAll(".task-item__meta .task-item__detail");
        Assert.Equal(
            ["task-item__detail--kind", "task-item__detail--steps", "task-item__detail--note", "task-item__detail--blocked", "task-item__detail--group"],
            details.Select(detail => detail.ClassList.Single(name => name.StartsWith("task-item__detail--", StringComparison.Ordinal))));

        // The mark stands in for the content glyphs: the step count and the note
        // follow it as words alone, one statement, and the wait keeps its ⏳
        // after that statement rather than splitting it.
        Assert.Equal(["✨", "⏳"], details.SelectMany(detail => detail.QuerySelectorAll(".task-item__glyph")).Select(glyph => glyph.TextContent));
    }

    [Fact]
    public async Task EachPickerSaysWhichRowItIsFor()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog");
        var row = await host.WriteEntryAsync("# Provision the box\n`task`\n");

        var pane = host.Render();

        // A column of these reads as one control repeated unless each says whose it
        // is — the same reason the row's pencil is "Rename Provision the box".
        Assert.Equal("Change status of Provision the box", Picker(pane, row, "row-status-badge").GetAttribute("aria-label"));
        Assert.Equal("Change repository of Provision the box", Picker(pane, row, "row-repo-badge").GetAttribute("aria-label"));
    }

    [Fact]
    public async Task ChangingARowsStatusWritesItToTheEntry()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog");
        var row = await host.WriteEntryAsync("# Provision the box\n`task`\n");

        var pane = host.Render();
        await Picker(pane, row, "row-status-badge").ChangeAsync(new() { Value = nameof(EntryStatus.Ready) });

        // The markdown is canonical, so that is where the assertion is: the token is
        // what survives a restart, and the row is redrawn from it.
        Assert.Contains("`!ready`", row.RawText, StringComparison.Ordinal);
        Assert.Equal(EntryStatus.Ready, row.PreviewStatus);
        Assert.Equal(nameof(EntryStatus.Ready), Picker(pane, row, "row-status-badge").GetAttribute("value"));
    }

    [Fact]
    public async Task FinishingARowFromTheListLeavesItInTheOpenListUntilTicked()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Provision the box\n`task`\n");

        var pane = host.Render();
        Assert.Empty(pane.FindAll("[data-testid='entry-list-completed']"));

        await Picker(pane, row, "row-status-badge").ChangeAsync(new() { Value = nameof(EntryStatus.Done) });

        // Done is one more word on the row and not what the list groups on: the
        // fold is the circle's, and a status that says the work is over leaves the
        // row where the person can still look at it before ticking it off.
        Assert.True(row.PreviewStatus is EntryStatus.Done);
        Assert.False(row.IsPreviewCompleted);
        Assert.Empty(pane.FindAll("[data-testid='entry-list-completed']"));
        Assert.NotNull(pane.Find($"[data-testid='{RowTestId(row)}']"));
    }

    [Fact]
    public async Task ChangingARowsRepositoryRetargetsItAndRepaintsTheMark()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs");
        Assert.IsType<Ok>(host.GitHub.Settings.SetShowRepositoryColours(true).Value);
        var row = await host.WriteEntryAsync("# Provision the box\n`task` `@errands` `repo:backlog`\n");

        var pane = host.Render();
        Assert.Contains("repo-mark--1", Row(pane, row).ClassName);

        await Picker(pane, row, "row-repo-badge").ChangeAsync(new() { Value = "docs" });

        // Targeting is a `repo:` write, and the stripe is derived from it rather than
        // set beside it, so it follows or the two disagree about which project the
        // row belongs to. The area is untouched: which pile the reader filed this
        // under is their decision and not one the repository picker gets to make.
        Assert.Equal(["docs"], row.PreviewRepoIds);
        Assert.Equal("errands", row.PreviewArea);
        Assert.Contains("repo-mark--2", Row(pane, row).ClassName);
    }

    [Fact]
    public async Task ARowCanBeUntargetedFromTheList()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog");
        Assert.IsType<Ok>(host.GitHub.Settings.SetShowRepositoryColours(true).Value);
        var row = await host.WriteEntryAsync("# Provision the box\n`task` `repo:backlog`\n");

        var pane = host.Render();

        // Brain leads the list, ahead of every repository.
        var first = Picker(pane, row, "row-repo-badge").QuerySelectorAll("option")[0];
        Assert.Equal(string.Empty, first.GetAttribute("value"));
        Assert.Equal("Brain", first.TextContent.Trim());

        await Picker(pane, row, "row-repo-badge").ChangeAsync(new() { Value = string.Empty });

        // The empty option is "Brain", and it has to mean it: a picker that could
        // only ever move an entry between repositories would be one that made the
        // first choice permanent. Brain is filing the entry against no repository
        // (local ADR 0092 §9), so picking it clears the token.
        Assert.Empty(row.PreviewRepoIds);
        Assert.DoesNotContain("repo-mark", Row(pane, row).ClassName);
    }

    /// <summary>
    /// The regression: every entry an Import brought in read "No repo".
    /// <para>
    /// A plan files its entries under a pile — <c>@repos</c> in the generator's own
    /// grammar sample — and names the repository in <c>repo:</c>, which is what
    /// <c>.devbook/design/content-editing.md#scheduling-and-dependency-tokens</c> says that
    /// token is for. The picker resolved the <em>area</em> instead, found no
    /// configured repository called "repos", and reported the entry as targeting
    /// nothing while its stored <c>repo_ids</c> said otherwise.
    /// </para>
    /// <para>
    /// Written as an entry in the shape a plan produces rather than by running
    /// Import, because Import is not what was broken: it parses, resolves and
    /// stores the target correctly, and any save path — a hand-typed <c>repo:</c>
    /// included — lands the same entry here.
    /// </para>
    /// </summary>
    [Fact]
    public async Task AnImportedEntrySaysWhichRepositoryItsPlanNamed()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog-desktop = JSdotNet/Backlog");
        var row = await host.WriteEntryAsync(
            "# Add the command\n`prompt` `*high` `!ready` `@repos` `id:add-command` `repo:backlog-desktop`\n");

        var pane = host.Render();

        Assert.Equal("backlog-desktop", Picker(pane, row, "row-repo-badge").GetAttribute("value"));

        // And the pile it was filed under is still the pile it was filed under.
        Assert.Equal("repos", row.PreviewArea);
    }

    [Fact]
    public async Task ChangingTheRepositoryLeavesASecondTargetAlone()
    {
        using var host = await TasksPaneHost.CreateAsync(
            "backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs", "specs = JSdotNet/Specs");
        var row = await host.WriteEntryAsync("# Provision the box\n`task` `repo:backlog` `repo:specs`\n");

        var pane = host.Render();
        await Picker(pane, row, "row-repo-badge").ChangeAsync(new() { Value = "docs" });

        // One entry may target several repositories, and this control speaks about
        // one of them. Replacing the whole list from a single-choice picker would
        // silently drop the second repository somebody typed.
        Assert.Equal(["docs", "specs"], row.PreviewRepoIds);
    }

    [Fact]
    public async Task TheRepositoryPickerIsAbsentWhenNoRepositoryIsConfigured()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Provision the box\n`task` `@errands`\n");

        var pane = host.Render();

        // Nothing to pick. An empty picker offering only "No repo" would be a
        // control whose one option is the state it is already in — and the pane
        // makes the same call in the panel, from the same list.
        Assert.Null(Row(pane, row).QuerySelector("[data-testid='row-repo-badge']"));
        Assert.NotNull(Row(pane, row).QuerySelector("[data-testid='row-status-badge']"));
    }

    /// <summary>
    /// Reaching for a picker is not reaching for the row it is on.
    /// <para>
    /// Opening a row, renaming it and re-ranking it all start from gestures the
    /// pointer or the keyboard could plausibly make while aiming at a control at the
    /// end of it, and each is stopped by a different arrangement: the click by the
    /// action slot, which already stops <c>click</c> and <c>mousedown</c> before the
    /// row sees either; the keys by where the handlers are, since the row's own key
    /// handling sits on its title button and the list's on its add field, both of
    /// which are siblings of the picker rather than ancestors of it.
    /// </para>
    /// <para>
    /// Asserted as "nothing up the tree is listening", because that is literally the
    /// claim. bUnit bubbles an event the way the browser does and stops where the
    /// markup says to, so a gesture from the picker that reaches no handler at all is
    /// the strongest form of the guarantee — there is no handler left to have been
    /// suppressed by luck. The same gesture on the row's own body is the control
    /// case, and it does what it has always done.
    /// </para>
    /// </summary>
    [Fact]
    public async Task OperatingAPickerDoesNotOpenRenameOrReorderTheRow()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog");
        var first = await host.WriteEntryAsync("# Provision the box\n`task`\n");
        var second = await host.WriteEntryAsync("# Write it up\n`task`\n");

        var pane = host.Render();

        // The second entry is the open one — writing an entry opens it — so the row
        // under test is deliberately not the selected one, and a click that reached
        // the row would be visible as the panel changing entries.
        Assert.Same(second, host.State.SelectedRow);

        var picker = Picker(pane, first, "row-status-badge");

        await Assert.ThrowsAsync<MissingEventHandlerException>(() => picker.ClickAsync(new()));
        await Assert.ThrowsAsync<MissingEventHandlerException>(
            () => picker.KeyDownAsync(new KeyboardEventArgs { Key = "Enter" }));
        await Assert.ThrowsAsync<MissingEventHandlerException>(
            () => picker.KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp", AltKey = true }));

        Assert.Same(second, host.State.SelectedRow);
        Assert.Null(Row(pane, first).QuerySelector($"[data-testid='{RowTestId(first)}-rename']"));
        Assert.Equal([first, second], host.State.FilteredRows);

        // Drag needs no guard of its own here. Reordering is a pointer gesture the
        // shared library runs from the document, and it declines any press landing
        // in the action slot — so what keeps these pickers out of it is where they
        // are rendered, not an attribute on them. The pair used to carry a
        // draggable="false" and a dragstart stopPropagation for the native drag the
        // row no longer uses; this asserts the slot, which is what now answers.
        var pickers = Row(pane, first).QuerySelector(".task-item__actions .entry-row__pickers");

        Assert.NotNull(pickers);
        Assert.False(pickers.HasAttribute("draggable"));

        // The link handle is the row's own, beside that slot rather than inside it.
        // It has to be: the whole point of the slot is that a press landing in it
        // is the host's, and a handle in there would be a press origin the gesture
        // has already agreed to decline.
        Assert.Null(Row(pane, first).QuerySelector(".task-item__actions .task-item__link"));
        Assert.NotNull(Row(pane, first).QuerySelector(".task-item__link"));

        // And the row itself still opens, so what the picker is not reaching is a
        // live control rather than one that had already gone.
        await pane.Find($"[data-testid='{RowTestId(first)}-open']").ClickAsync(new());
        Assert.Same(first, host.State.SelectedRow);
    }

    [Fact]
    public async Task TheStatusIsNotAlsoDrawnAsAReadOnlyBadge()
    {
        using var host = await TasksPaneHost.CreateAsync();
        var row = await host.WriteEntryAsync("# Provision the box\n`task` `!in-progress`\n");

        var pane = host.Render();

        // The picker states it. A badge saying the same word two elements to the
        // left would be the row telling the reader twice, and the one they cannot
        // act on would be the one their eye lands on first.
        Assert.Null(pane.Find($"[data-testid='{RowTestId(row)}']").QuerySelector($"[data-testid='{RowTestId(row)}-status']"));
        Assert.Empty(pane.FindAll(".task-item__status"));
    }

    [Fact]
    public async Task TheAreaStaysOnTheMetadataLineWhateverThePickerSays()
    {
        using var host = await TasksPaneHost.CreateAsync("backlog = JSdotNet/Backlog");
        var targeted = await host.WriteEntryAsync("# Provision the box\n`task` `@backlog` `repo:backlog`\n");
        var piled = await host.WriteEntryAsync("# Buy milk\n`task` `@errands`\n");

        var pane = host.Render();

        // The line used to be dropped whenever the area was spelled like the
        // repository the picker was showing. It is not dropped now, because the two
        // are different facts: the first row is filed under a pile called "backlog"
        // *and* targets the backlog repository, and only the row's own line says the
        // first of those.
        Assert.Contains("backlog", Row(pane, targeted).QuerySelector(".task-item__meta")!.TextContent);
        Assert.Contains("errands", Row(pane, piled).QuerySelector(".task-item__meta")!.TextContent);
    }
}
