using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.UI.Components.Devbook;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Work.UnitTests.UI.Tasks;

/// <summary>
/// The Devbook pages and chapters an entry points at, on the open entry and on its
/// row: one chip per reference with what the devbook says about it now, a way to
/// drop one and add another, and a way to open one in the Devbook pane.
/// <para>
/// The references are the entry's own field rather than tokens in its text, so
/// every write here goes through <see cref="TaskHandlersDouble.SetDevbookReferencesAsync"/>
/// and is asserted against the store, not the markdown. What a reference resolves
/// to comes from <see cref="FakeDevbookReferenceResolver"/>; the adapter that reads a
/// real folder is tested where it lives.
/// </para>
/// <para>
/// bUnit swallows an exception thrown by an event handler, and the chips resolve
/// off the render thread, so every outcome is asserted with
/// <c>WaitForAssertion</c> rather than straight after the gesture.
/// </para>
/// </summary>
[Collection(WorkspaceSettingsCollection.Name)]
public sealed class EntryDevbookReferencesTests
{
    private const string TaskChapter = ".devbook/domain/tasks/domain.md#task";
    private const string TasksPage = ".devbook/domain/tasks/domain.md";
    private const string RenamedChapter = ".devbook/domain/tasks/domain.md#renamed";
    private const string Entry = "# Link the chapter\n`task` `repo:backlog`\n\nPoint at the spec.\n";

    private static readonly string[] Repositories = ["backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs"];

    [Fact]
    public async Task Each_reference_is_a_chip_with_its_title_its_status_and_a_mark_when_broken()
    {
        var devbook = new FakeDevbookReferenceResolver()
            .Chapter(TaskChapter, "Task", "active")
            .Page(TasksPage, "Tasks domain")
            .Broken(RenamedChapter, DevbookReferenceState.UnknownHeading);
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [TaskChapter, TasksPage, RenamedChapter]);

        var pane = host.Render();

        pane.WaitForAssertion(() =>
        {
            var chips = pane.FindAll("[data-testid='entry-devbook-reference']");
            Assert.Equal(["Task", "Tasks domain", "renamed"], chips.Select(chip => chip.QuerySelector(".devbook-chip__label")!.TextContent.Trim()));

            Assert.Equal(TaskChapter, chips[0].QuerySelector(".devbook-chip__label")!.GetAttribute("title"));
            Assert.Equal("active", chips[0].QuerySelector(".badge--status")!.TextContent.Trim());

            // A page has no status, and a page is not broken.
            Assert.Null(chips[1].QuerySelector(".badge--status"));
            Assert.Null(chips[1].QuerySelector(".devbook-chip__broken"));

            var mark = chips[2].QuerySelector(".devbook-chip__broken");
            Assert.NotNull(mark);
            Assert.Contains("heading", mark!.GetAttribute("aria-label"), StringComparison.OrdinalIgnoreCase);
        });
    }

    [Theory]
    [InlineData(DevbookReferenceState.UnknownPage, "page")]
    [InlineData(DevbookReferenceState.OutsideDevbook, "devbook folder")]
    public async Task Every_broken_state_says_what_is_wrong(DevbookReferenceState state, string words)
    {
        const string reference = "docs/handbook.md";
        var devbook = new FakeDevbookReferenceResolver().Broken(reference, state);
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [reference]);

        var pane = host.Render();

        pane.WaitForAssertion(() =>
            Assert.Contains(words, pane.Find("[data-testid='entry-devbook-reference'] .devbook-chip__broken").GetAttribute("aria-label"), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task References_are_read_against_the_repository_the_entry_is_filed_under()
    {
        var devbook = new FakeDevbookReferenceResolver().Chapter(TaskChapter, "Task");
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync("# Write the changelog\n`task` `repo:docs`\n\nSay what shipped.\n");
        await host.State.SetDevbookReferencesAsync(row, [TaskChapter]);

        var pane = host.Render();

        pane.WaitForAssertion(() => Assert.Equal("Task", pane.Find("[data-testid='entry-devbook-reference'] .devbook-chip__label").TextContent.Trim()));
        Assert.Contains("docs", devbook.ResolvedFor);
    }

    [Fact]
    public async Task An_entry_filed_nowhere_reads_its_references_against_the_scoped_repository()
    {
        var devbook = new FakeDevbookReferenceResolver().Chapter(TaskChapter, "Task");
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync("# Unfiled\n`task`\n\nNo repository.\n");
        host.State.SetRepositoryFilter("docs");

        Assert.Null(host.State.RepositoryFor(row));
        Assert.Equal("docs", host.State.DevbookRepositoryAliasFor(row));
    }

    /// <summary>A note in the owner's Brain (local ADR 0092 §13) wears the Brain's chip, not
    /// a repository chapter's: titled from the Brain when it resolved, the address and
    /// the reason when it did not, and removable either way.</summary>
    [Fact]
    public async Task A_brain_note_is_a_brain_chip_that_says_when_it_is_not_in_this_brain_and_can_be_removed()
    {
        const string found = "#brain:projects/sync.md";
        const string missing = "#brain:projects/gone.md";
        var devbook = new FakeDevbookReferenceResolver()
            .BrainNote(found, DevbookReferenceState.Page, "Sync rework")
            .BrainNote(missing, DevbookReferenceState.UnknownPage)
            .Chapter(TaskChapter, "Task");
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [found, missing, TaskChapter]);

        var pane = host.Render();

        pane.WaitForAssertion(() =>
        {
            var brain = pane.FindAll("[data-testid='entry-devbook-brain-reference']");
            Assert.Equal([found, missing], brain.Select(chip => chip.GetAttribute("data-note")));
            Assert.Equal("true", brain[0].GetAttribute("data-resolved"));
            Assert.Equal("Sync rework", brain[0].QuerySelector(".brain-note-chip__label")!.TextContent.Trim());
            Assert.Equal("false", brain[1].GetAttribute("data-resolved"));
            Assert.Contains("Not in your Brain", brain[1].QuerySelector(".brain-note-chip__unresolved")!.GetAttribute("aria-label"), StringComparison.Ordinal);

            // The repository chapter keeps its own chip.
            Assert.Equal([TaskChapter], pane.FindAll("[data-testid='entry-devbook-reference']").Select(chip => chip.GetAttribute("data-reference")));
        });

        await pane.Find($"[data-note='{missing}'] .devbook-chip__remove").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Equal([found, TaskChapter], row.DevbookReferences));
    }

    [Fact]
    public async Task Removing_a_chip_writes_the_list_without_it()
    {
        var devbook = new FakeDevbookReferenceResolver().Chapter(TaskChapter, "Task").Page(TasksPage, "Tasks domain");
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [TaskChapter, TasksPage]);

        var pane = host.Render();
        pane.WaitForAssertion(() => Assert.Equal(2, pane.FindAll("[data-testid='entry-devbook-reference']").Count));

        await pane.Find($"[data-reference='{TaskChapter}'] .devbook-chip__remove").ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.Equal([TasksPage], row.DevbookReferences);
            Assert.Equal([TasksPage], pane.FindAll("[data-testid='entry-devbook-reference']").Select(chip => chip.GetAttribute("data-reference")));
        });

        var stored = (await host.EntriesElsewhere().ListAsync(TestContext.Current.CancellationToken)).Single(entry => entry.Id == row.Id);
        Assert.Equal([TasksPage], stored.DevbookReferences);
    }

    [Fact]
    public async Task The_picker_offers_the_repository_s_pages_and_chapters_by_folder_and_adds_one()
    {
        var devbook = new FakeDevbookReferenceResolver().Chapter(TaskChapter, "Task", "active");
        devbook.Targets["backlog"] =
        [
            new DevbookReferenceTarget(TasksPage, "Tasks domain", "domain", 0, null),
            new DevbookReferenceTarget(TaskChapter, "Task", "domain", 2, "active"),
            new DevbookReferenceTarget(".devbook/arc42/09-decisions.md", "Decisions", "arc42", 0, null)
        ];
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);

        var pane = host.Render();

        await pane.Find("[data-testid='entry-action-devbook-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-devbook-select'] input").FocusAsync(new());

        pane.WaitForAssertion(() =>
        {
            var groups = pane.FindAll("[data-testid='entry-devbook-select'] .tag-select__group-label").Select(label => label.TextContent.Trim());
            Assert.Equal(["domain", "arc42"], groups);

            var options = pane.FindAll("[data-testid='entry-devbook-select'] [role='option']");
            Assert.Equal(["Tasks domain", "Task", "Decisions"], options.Select(option => option.QuerySelector(".tag-select__option-label")!.TextContent));

            // A chapter says which page it is a heading of; a page says it is one.
            Assert.Contains("Tasks domain", options[1].QuerySelector(".tag-select__hint")!.TextContent, StringComparison.Ordinal);
        });

        await pane.FindAll("[data-testid='entry-devbook-select'] [role='option']")[1].ClickAsync(new());

        pane.WaitForAssertion(() =>
        {
            Assert.Equal([TaskChapter], row.DevbookReferences);
            Assert.Equal("Task", pane.Find("[data-testid='entry-devbook-reference'] .devbook-chip__label").TextContent.Trim());
        });

        // The picker draws no chips of its own: the chips above are the selection.
        Assert.Empty(pane.FindAll("[data-testid='entry-devbook-select'] .tag-select__chip"));
    }

    [Fact]
    public async Task A_typed_path_and_anchor_is_accepted()
    {
        var devbook = new FakeDevbookReferenceResolver();
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);

        var pane = host.Render();

        await pane.Find("[data-testid='entry-action-devbook-set']").ClickAsync(new());
        var input = pane.Find("[data-testid='entry-devbook-select'] input");
        await input.FocusAsync(new());
        await input.InputAsync(new ChangeEventArgs { Value = ".devbook/arc42/09-decisions.md#storage" });
        await pane.Find("[data-testid='entry-devbook-select'] input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        pane.WaitForAssertion(() => Assert.Equal([".devbook/arc42/09-decisions.md#storage"], row.DevbookReferences));
    }

    [Fact]
    public async Task A_refused_reference_is_said_on_the_entry_and_on_a_toast_and_nothing_is_written()
    {
        var devbook = new FakeDevbookReferenceResolver().Chapter(TaskChapter, "Task");
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [TaskChapter]);

        var pane = host.Render();

        await pane.Find("[data-testid='entry-action-devbook-set']").ClickAsync(new());
        var input = pane.Find("[data-testid='entry-devbook-select'] input");
        await input.FocusAsync(new());
        await input.InputAsync(new ChangeEventArgs { Value = "not a reference" });
        await pane.Find("[data-testid='entry-devbook-select'] input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        pane.WaitForAssertion(() =>
        {
            Assert.NotEmpty(pane.Find("[data-testid='entry-devbook-error']").TextContent.Trim());
            Assert.Equal(AppSaveState.Error, host.State.SaveState);
        });

        Assert.Contains(host.Toasts.Visible, toast => toast.TestId == "entry-devbook-refused");
        Assert.Equal([TaskChapter], row.DevbookReferences);

        var stored = (await host.EntriesElsewhere().ListAsync(TestContext.Current.CancellationToken)).Single(entry => entry.Id == row.Id);
        Assert.Equal([TaskChapter], stored.DevbookReferences);
    }

    [Fact]
    public async Task The_next_accepted_write_clears_the_refusal()
    {
        var devbook = new FakeDevbookReferenceResolver().Chapter(TaskChapter, "Task");
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);

        await host.State.SetDevbookReferencesAsync(row, ["not a reference"]);
        Assert.NotNull(row.DevbookReferenceError);

        await host.State.AddDevbookReferenceAsync(row, TaskChapter);

        Assert.Null(row.DevbookReferenceError);
        Assert.Equal([TaskChapter], row.DevbookReferences);
    }

    [Fact]
    public async Task Pressing_a_chip_asks_the_shell_to_open_it_in_the_entry_s_repository()
    {
        var devbook = new FakeDevbookReferenceResolver().Chapter(TaskChapter, "Task");
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync("# Write the changelog\n`task` `repo:docs`\n\nSay what shipped.\n");
        await host.State.SetDevbookReferencesAsync(row, [TaskChapter]);

        DevbookReferenceRequest? asked = null;
        var pane = host.Context.Render<TasksPane>(parameters => parameters
            .Add(p => p.OnOpenDevbookReference, (DevbookReferenceRequest request) => asked = request));

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='entry-devbook-reference'] button.devbook-chip__label")));
        await pane.Find("[data-testid='entry-devbook-reference'] button.devbook-chip__label").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Equal(new DevbookReferenceRequest("docs", TaskChapter), asked));
    }

    /// <summary>Requirement "A Brain reference names a note",
    /// .devbook/domain/work/requirements.task.md.</summary>
    [Fact]
    public async Task A_bare_Brain_address()
    {
        // Given a task's Devbook picker
        var devbook = new FakeDevbookReferenceResolver().Chapter(TaskChapter, "Task");
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [TaskChapter]);
        var pane = host.Render();
        await pane.Find("[data-testid='entry-action-devbook-set']").ClickAsync(new());
        var input = pane.Find("[data-testid='entry-devbook-select'] input");
        await input.FocusAsync(new());

        // When the person enters a Brain address with no note path
        await input.InputAsync(new ChangeEventArgs { Value = "#brain:" });
        await pane.Find("[data-testid='entry-devbook-select'] input").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        // Then the reference is refused
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.Find("[data-testid='entry-devbook-error']").TextContent.Trim()));
        Assert.Contains(host.Toasts.Visible, toast => toast.TestId == "entry-devbook-refused");
        Assert.Equal([TaskChapter], row.DevbookReferences);
        var stored = (await host.EntriesElsewhere().ListAsync(TestContext.Current.CancellationToken)).Single(entry => entry.Id == row.Id);
        Assert.Equal([TaskChapter], stored.DevbookReferences);
    }

    /// <summary>Requirement "Only the owner sees a Brain note resolved",
    /// .devbook/domain/work/requirements.task.md. A device that is not the owner's has
    /// no Brain to read the note from, so the composed resolver leaves the reference
    /// unverified (BrainDevbookReferenceResolver); the entry shows it as its address,
    /// not as a note this Brain lacks.</summary>
    [Fact]
    public async Task Another_person_s_view()
    {
        // Given a task referencing a note in its owner's Brain, read on a device with no
        // Brain of that owner's — the note's title known only to the owner
        const string note = "#brain:projects/sync.md";
        var devbook = new FakeDevbookReferenceResolver().BrainNote(note, DevbookReferenceState.Unverified, "Sync rework");
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [note]);
        await host.State.SelectAsync(null);

        // When another person opens the task
        await host.OpenAsync(row);
        var pane = host.Render();

        // Then the reference shows as its address, with no error
        pane.WaitForAssertion(() =>
        {
            var chip = pane.Find("[data-testid='entry-devbook-brain-reference']");
            Assert.Equal(note, chip.QuerySelector(".brain-note-chip__label")!.TextContent.Trim());
            Assert.Equal(Backlog.UI.Components.Brain.BrainNoteChip.NotInYourBrain,
                chip.QuerySelector(".brain-note-chip__unresolved")!.GetAttribute("aria-label"));
        });
        Assert.Empty(pane.FindAll("[data-testid='entry-devbook-error']"));
        Assert.Empty(pane.FindAll(".devbook-chip__broken"));
        Assert.NotEqual(AppSaveState.Error, host.State.SaveState);
    }

    // --- the acceptance checklist ----------------------------------------------

    private const string ScenarioPage = ".devbook/domain/work/set-up-and-fill-the-backlog.md";
    private const string Requirement = ".devbook/domain/work/requirements.md#requirement-columns-follow-the-status-order";

    private static ScenarioPartEvidence Part(string anchor, string title, ScenarioPartState state, bool ran = true) =>
        new($"{ScenarioPage}#{anchor}", ScenarioPage, "Set up and fill the backlog", "set-up-and-fill-the-backlog", anchor, title, state,
            ran ? new DateTimeOffset(2026, 10, 7, 8, 30, 0, TimeSpan.Zero) : null);

    [Fact]
    public async Task Scenario_parts_are_an_acceptance_checklist_with_how_many_pass()
    {
        var devbook = new FakeDevbookReferenceResolver()
            .Chapter(TaskChapter, "Task")
            .Scenario($"{ScenarioPage}#statuses-are-set-up", "Statuses are set up", Part("statuses-are-set-up", "Statuses are set up", ScenarioPartState.Passed))
            .Scenario(Requirement, "Requirement: Columns follow the status order",
                Part("statuses-are-set-up", "Statuses are set up", ScenarioPartState.Passed),
                Part("an-item-is-moved", "An item is moved", ScenarioPartState.Stale),
                Part("a-new-item-lands-in-backlog", "A new item lands in Backlog", ScenarioPartState.NeverRun, ran: false));
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [TaskChapter, $"{ScenarioPage}#statuses-are-set-up", Requirement]);

        var pane = host.Render();

        pane.WaitForAssertion(() =>
        {
            var list = pane.Find("[data-testid='entry-acceptance']");
            Assert.Equal("Acceptance · scenario parts", list.GetAttribute("aria-label"));

            // A part named by its page and by the requirement is one row.
            Assert.Equal("1 of 3 passing · not proved", pane.Find("[data-testid='entry-acceptance-count']").TextContent.Trim());
            Assert.Empty(pane.FindAll("[data-testid='entry-acceptance-proved']"));

            var rows = pane.FindAll("[data-testid='entry-acceptance-part']");
            Assert.Equal(["passed", "stale", "never-run"], rows.Select(part => part.GetAttribute("data-state")));
            Assert.Equal("Statuses are set up", rows[0].QuerySelector(".scenario-checklist__part")!.TextContent.Trim());

            // The quiet line names the page by its stem — its run folder — and when it ran.
            var line = rows[0].QuerySelector(".scenario-checklist__run")!.TextContent.Trim();
            Assert.StartsWith("set-up-and-fill-the-backlog · ", line, StringComparison.Ordinal);
            Assert.Contains("2026", line, StringComparison.Ordinal);
            Assert.Equal("set-up-and-fill-the-backlog · Never run", rows[2].QuerySelector(".scenario-checklist__run")!.TextContent.Trim());
            Assert.Equal("Scenario stale", rows[1].QuerySelector(".devbook-scenario-dot")!.GetAttribute("aria-label"));
        });
    }

    /// <summary>Requirement "A proved task keeps its status",
    /// .devbook/domain/work/requirements.task.md. Proved is a signal: every part
    /// passed, the entry says so, and its status stays where it was.</summary>
    [Fact]
    public async Task Every_part_passes()
    {
        // Given an in-progress task whose three parts all pass
        var devbook = new FakeDevbookReferenceResolver()
            .Scenario(ScenarioPage, "Set up and fill the backlog",
                Part("statuses-are-set-up", "Statuses are set up", ScenarioPartState.Passed),
                Part("an-item-is-moved", "An item is moved", ScenarioPartState.Passed),
                Part("a-new-item-lands-in-backlog", "A new item lands in Backlog", ScenarioPartState.Passed));
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync("# Link the chapter\n`task` `!in-progress` `repo:backlog`\n\nPoint at the spec.\n");
        await host.State.SetDevbookReferencesAsync(row, [ScenarioPage]);
        await host.State.SelectAsync(null);

        // When the person opens it
        await host.OpenAsync(row);
        var pane = host.Render();

        // Then the checklist reads "3 of 3 passing · proved" and the task is still in progress
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("3 of 3 passing · proved", pane.Find("[data-testid='entry-acceptance-count']").TextContent.Trim());
            Assert.NotNull(pane.Find("[data-testid='entry-acceptance-proved']"));
        });
        Assert.Equal(EntryStatus.InProgress, row.PreviewStatus);
    }

    /// <summary>Requirement "A part reached two ways counts once",
    /// .devbook/domain/work/requirements.task.md.</summary>
    [Fact]
    public async Task A_part_and_its_journey()
    {
        // Given a task referencing a part and the journey holding it
        const string journey = ScenarioPage + "#set-up-and-fill-the-backlog";
        var devbook = new FakeDevbookReferenceResolver()
            .Scenario($"{ScenarioPage}#statuses-are-set-up", "Statuses are set up",
                Part("statuses-are-set-up", "Statuses are set up", ScenarioPartState.Passed))
            .Scenario(journey, "Set up and fill the backlog",
                Part("statuses-are-set-up", "Statuses are set up", ScenarioPartState.Passed),
                Part("an-item-is-moved", "An item is moved", ScenarioPartState.Failed));
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [$"{ScenarioPage}#statuses-are-set-up", journey]);

        // When the open task counts its parts
        var pane = host.Render();

        // Then the part is counted once
        pane.WaitForAssertion(() =>
        {
            Assert.Equal("1 of 2 passing · not proved", pane.Find("[data-testid='entry-acceptance-count']").TextContent.Trim());
            Assert.Equal(["Statuses are set up", "An item is moved"],
                pane.FindAll("[data-testid='entry-acceptance-part']").Select(part => part.QuerySelector(".scenario-checklist__part")!.TextContent.Trim()));
        });
    }

    /// <summary>Requirement "A failed part names the step it stopped on",
    /// .devbook/domain/work/requirements.task.md. A failed part says which step its
    /// run stopped on, so the row names where it broke without opening the run.</summary>
    [Fact]
    public async Task A_run_stopped_on_step_2()
    {
        // Given a part whose last run failed on step 2
        var devbook = new FakeDevbookReferenceResolver()
            .Scenario(ScenarioPage, "Set up and fill the backlog",
                Part("statuses-are-set-up", "Statuses are set up", ScenarioPartState.Passed),
                Part("an-item-is-moved", "An item is moved", ScenarioPartState.Failed) with { FailedStep = 2 });
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [ScenarioPage]);

        // When the open task lists its parts
        var pane = host.Render();

        // Then the part's line ends "· step 2"
        pane.WaitForAssertion(() =>
        {
            var rows = pane.FindAll("[data-testid='entry-acceptance-part']");
            Assert.EndsWith(" · step 2", rows[1].QuerySelector(".scenario-checklist__run")!.TextContent.Trim(), StringComparison.Ordinal);
            Assert.DoesNotContain("step", rows[0].QuerySelector(".scenario-checklist__run")!.TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task References_that_stand_for_no_scenario_part_draw_no_checklist()
    {
        var devbook = new FakeDevbookReferenceResolver().Chapter(TaskChapter, "Task");
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [TaskChapter]);

        var pane = host.Render();

        pane.WaitForAssertion(() => Assert.Equal("Task", pane.Find("[data-testid='entry-devbook-reference'] .devbook-chip__label").TextContent.Trim()));
        Assert.Empty(pane.FindAll("[data-testid='entry-acceptance']"));
    }

    [Fact]
    public async Task Pressing_a_part_opens_it_in_the_devbook()
    {
        var devbook = new FakeDevbookReferenceResolver()
            .Scenario(ScenarioPage, "Set up and fill the backlog", Part("an-item-is-moved", "An item is moved", ScenarioPartState.Failed));
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [ScenarioPage]);

        DevbookReferenceRequest? asked = null;
        var pane = host.Context.Render<TasksPane>(parameters => parameters
            .Add(p => p.OnOpenDevbookReference, (DevbookReferenceRequest request) => asked = request));

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='entry-acceptance-part'] button.scenario-checklist__part")));
        await pane.Find("[data-testid='entry-acceptance-part'] button.scenario-checklist__part").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Equal(new DevbookReferenceRequest("backlog", $"{ScenarioPage}#an-item-is-moved"), asked));
    }

    [Fact]
    public async Task A_reference_to_no_page_is_not_offered_as_something_to_open()
    {
        var devbook = new FakeDevbookReferenceResolver().Broken("docs/handbook.md", DevbookReferenceState.OutsideDevbook);
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, ["docs/handbook.md"]);

        var pane = host.Context.Render<TasksPane>(parameters => parameters
            .Add(p => p.OnOpenDevbookReference, (DevbookReferenceRequest _) => { }));

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find("[data-testid='entry-devbook-reference'] .devbook-chip__broken")));
        Assert.Empty(pane.FindAll("[data-testid='entry-devbook-reference'] button.devbook-chip__label"));
    }

    [Fact]
    public async Task A_row_with_references_shows_a_book_and_how_many()
    {
        var devbook = new FakeDevbookReferenceResolver();
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var linked = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(linked, [TaskChapter, TasksPage]);
        await host.WriteEntryAsync("# Nothing linked\n`task`\n\nPlain.\n");

        var pane = host.Render();

        var indicators = pane.FindAll("[data-testid='entry-list'] [data-testid='entry-devbook-indicator']");
        var indicator = Assert.Single(indicators);
        Assert.Contains("2", indicator.TextContent, StringComparison.Ordinal);
        Assert.Equal("2 Devbook references", indicator.GetAttribute("aria-label"));
    }

    // --- The picker while the devbook is still being read ---------------------

    private static DevbookReferenceTarget[] TasksTargets =>
    [
        new(TasksPage, "Tasks domain", "domain", 0, null),
        new(TaskChapter, "Task", "domain", 2, "active"),
        new(".devbook/domain/tasks/features.md", "Tasks", "domain", 0, null)
    ];

    private static async Task OpenPickerAsync(IRenderedComponent<TasksPane> pane)
    {
        await pane.Find("[data-testid='entry-action-devbook-set']").ClickAsync(new());
        await pane.Find("[data-testid='entry-devbook-select'] input").FocusAsync(new());
    }

    private static IEnumerable<string> OfferedTitles(IRenderedComponent<TasksPane> pane) =>
        pane.FindAll("[data-testid='entry-devbook-select'] [role='option'] .tag-select__option-label").Select(label => label.TextContent);

    /// <summary>
    /// A devbook with nothing to list yet — its database still being built when the
    /// picker first asked — is asked again while the picker stays open, and what it
    /// lists then is offered without the reader having to close and reopen it.
    /// <para>
    /// This is the reported new-task picker that offered only <c>Add "task"</c>: the
    /// empty first answer was held for the repository and nothing ever asked again.
    /// </para>
    /// </summary>
    [Fact]
    public async Task Targets_the_devbook_lists_after_an_empty_first_answer_reach_the_open_picker()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 2, 9, 0, 0, TimeSpan.Zero));
        var devbook = new FakeDevbookReferenceResolver();
        using var host = await TasksPaneHost.CreateAsync(roadmapTags: null, Repositories, clock: clock, devbookReferences: devbook);
        await host.WriteEntryAsync(Entry);

        var pane = host.Render();
        await OpenPickerAsync(pane);

        pane.WaitForAssertion(() => Assert.Contains("backlog", devbook.ListedFor));
        Assert.Empty(OfferedTitles(pane));

        devbook.Targets["backlog"] = TasksTargets;
        await pane.InvokeAsync(() => clock.Advance(TimeSpan.FromSeconds(5)));

        pane.WaitForAssertion(() => Assert.Equal(["Tasks domain", "Task", "Tasks"], OfferedTitles(pane)));

        // Still the same open picker, still with the focus in it.
        Assert.Equal("true", pane.Find("[data-testid='entry-devbook-select'] input").GetAttribute("aria-expanded"));
    }

    /// <summary>An entry with no repository yet has no devbook to list; once its
    /// repository is set the open picker offers that repository's pages.</summary>
    [Fact]
    public async Task The_open_picker_follows_the_entry_s_repository_once_it_is_set()
    {
        var devbook = new FakeDevbookReferenceResolver();
        devbook.Targets["backlog"] = TasksTargets;
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync("# Unfiled\n`task`\n\nNo repository yet.\n");

        var pane = host.Render();
        await OpenPickerAsync(pane);

        pane.WaitForAssertion(() => Assert.Contains(null, devbook.ListedFor));
        Assert.Empty(OfferedTitles(pane));

        await pane.InvokeAsync(() => host.State.ChangeRepositoryAsync(host.State.SelectedRow ?? row, "backlog"));

        pane.WaitForAssertion(() => Assert.Equal(["Tasks domain", "Task", "Tasks"], OfferedTitles(pane)));
        Assert.Equal("true", pane.Find("[data-testid='entry-devbook-select'] input").GetAttribute("aria-expanded"));
    }

    /// <summary>A reload of the list builds a new row for every entry, the open one
    /// included. The picker, its query and its list are the reader's and stay put.</summary>
    [Fact]
    public async Task The_open_picker_keeps_its_query_across_a_reload_of_the_entry()
    {
        var devbook = new FakeDevbookReferenceResolver();
        devbook.Targets["backlog"] = TasksTargets;
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        await host.WriteEntryAsync(Entry);

        var pane = host.Render();
        await OpenPickerAsync(pane);
        await pane.Find("[data-testid='entry-devbook-select'] input").InputAsync(new ChangeEventArgs { Value = "Tasks d" });
        pane.WaitForAssertion(() => Assert.Equal(["Tasks domain"], OfferedTitles(pane)));

        await host.WriteFromElsewhereAsync("# Another\n`task`\n\nFrom the other machine.\n");
        await pane.InvokeAsync(host.State.ReloadFromStoreAsync);

        pane.WaitForAssertion(() =>
        {
            var input = pane.Find("[data-testid='entry-devbook-select'] input");
            Assert.Equal("Tasks d", input.GetAttribute("value"));
            Assert.Equal("true", input.GetAttribute("aria-expanded"));
            Assert.Equal(["Tasks domain"], OfferedTitles(pane));
        });
    }

    /// <summary>The placeholder invites a path, so a path finds the page: the query
    /// is matched against the stored reference as well as the title.</summary>
    [Fact]
    public async Task The_picker_finds_a_page_by_its_path()
    {
        var devbook = new FakeDevbookReferenceResolver();
        devbook.Targets["backlog"] = TasksTargets;
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        await host.WriteEntryAsync(Entry);

        var pane = host.Render();
        await OpenPickerAsync(pane);
        await pane.Find("[data-testid='entry-devbook-select'] input").InputAsync(new ChangeEventArgs { Value = "features.md" });

        pane.WaitForAssertion(() => Assert.Equal(["Tasks"], OfferedTitles(pane)));
    }

    /// <summary>A real devbook offers well over a thousand pages and chapters. An
    /// empty query draws a page of them and says how many more there are, rather
    /// than drawing all of them on every keystroke.</summary>
    [Fact]
    public async Task A_large_devbook_draws_a_page_of_options_and_says_how_many_more_match()
    {
        var devbook = new FakeDevbookReferenceResolver();
        devbook.Targets["backlog"] =
        [
            .. Enumerable.Range(1, 400).Select(i => new DevbookReferenceTarget($".devbook/domain/tasks/page-{i}.md", $"Page {i}", "domain", 0, null))
        ];
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        await host.WriteEntryAsync(Entry);

        var pane = host.Render();
        await OpenPickerAsync(pane);

        pane.WaitForAssertion(() =>
        {
            var drawn = pane.FindAll("[data-testid='entry-devbook-select'] [role='option']").Count;
            Assert.InRange(drawn, 1, 100);
            Assert.Contains($"{400 - drawn} more", pane.Find("[data-testid='entry-devbook-select'] .tag-select__more").TextContent, StringComparison.Ordinal);
        });
    }

    // --- The picker's open state belongs to the entry it was opened on ----------

    private const string FocusIdentifier = "Blazor._internal.domWrapper.focus";

    private static int FocusCalls(TasksPaneHost host) =>
        host.Context.JSInterop.Invocations.Count(invocation => invocation.Identifier == FocusIdentifier);

    /// <summary>
    /// The picker is one per pane, not one per entry, so it has to be put away when
    /// the entry it was opened on goes. Switching rows did; closing the panel and
    /// then starting a new entry did not, and the new entry's panel opened with
    /// the picker already open — pressing "Link a Devbook chapter" then closed it.
    /// </summary>
    [Fact]
    public async Task Closing_the_panel_puts_the_picker_away_so_a_new_entry_opens_without_it()
    {
        var devbook = new FakeDevbookReferenceResolver();
        devbook.Targets["backlog"] = TasksTargets;
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        await host.WriteEntryAsync(Entry);

        var pane = host.Render();
        await OpenPickerAsync(pane);
        Assert.NotEmpty(pane.FindAll("[data-testid='entry-devbook-select']"));

        await pane.Find("[data-testid='close-entry-button']").ClickAsync(new());
        pane.WaitForAssertion(() => Assert.Null(host.State.SelectedRow));

        await pane.InvokeAsync(() => host.WriteEntryAsync("# Next one\n`task` `repo:backlog`\n\nA new entry.\n"));

        pane.WaitForAssertion(() =>
        {
            Assert.NotNull(host.State.SelectedRow);
            Assert.Equal("false", pane.Find("[data-testid='entry-action-devbook-set']").GetAttribute("aria-expanded"));
            Assert.Empty(pane.FindAll("[data-testid='entry-devbook-select']"));
        });

        // And the first press opens it, rather than closing a picker left over.
        await pane.Find("[data-testid='entry-action-devbook-set']").ClickAsync(new());
        Assert.NotEmpty(pane.FindAll("[data-testid='entry-devbook-select']"));
    }

    /// <summary>Escape in the picker is about the picker: it closes, the entry
    /// stays open, and the focus goes back to the action that opened it rather
    /// than off the panel.</summary>
    [Fact]
    public async Task Escape_in_the_picker_closes_the_picker_and_not_the_entry()
    {
        var devbook = new FakeDevbookReferenceResolver();
        devbook.Targets["backlog"] = TasksTargets;
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);

        var pane = host.Render();
        await OpenPickerAsync(pane);
        var before = FocusCalls(host);

        await pane.Find("[data-testid='entry-devbook-select'] input").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        pane.WaitForAssertion(() =>
        {
            Assert.Empty(pane.FindAll("[data-testid='entry-devbook-select']"));
            Assert.Equal(row.TaskId, host.State.SelectedRow?.TaskId);
            Assert.True(FocusCalls(host) > before);
        });

        // A second Escape, now on the panel itself, is what closes the entry.
        await pane.Find("[data-testid='entry-action-devbook-set']").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        pane.WaitForAssertion(() => Assert.Null(host.State.SelectedRow));
    }

    /// <summary>Pressing "Link a Devbook chapter" puts the caret in the picker, so
    /// the next key is the query.</summary>
    [Fact]
    public async Task Opening_the_picker_puts_the_focus_in_its_input()
    {
        var devbook = new FakeDevbookReferenceResolver();
        devbook.Targets["backlog"] = TasksTargets;
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        await host.WriteEntryAsync(Entry);

        var pane = host.Render();
        var before = FocusCalls(host);

        await pane.Find("[data-testid='entry-action-devbook-set']").ClickAsync(new());

        pane.WaitForAssertion(() => Assert.Equal(before + 1, FocusCalls(host)));
    }

    // --- A typed path without its .devbook/ --------------------------------------

    /// <summary>The chips and the picker show a page's path without the
    /// <c>.devbook/</c> every one of them starts with, so that is the form a reader
    /// types back. It is stored in the form the repository's own pages have.</summary>
    [Fact]
    public async Task A_typed_path_without_its_devbook_root_is_stored_as_the_page_it_names()
    {
        var devbook = new FakeDevbookReferenceResolver();
        devbook.Targets["backlog"] = TasksTargets;
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);

        await host.State.AddDevbookReferenceAsync(row, "domain/tasks/domain.md#task");

        Assert.Equal([TaskChapter], row.DevbookReferences);
    }

    /// <summary>A repository on the legacy layout keeps its folders at the root as
    /// <c>.domain/</c>; the page it lists is the form that is stored.</summary>
    [Fact]
    public async Task A_typed_path_takes_the_form_of_the_repository_s_own_page_on_the_legacy_layout()
    {
        var devbook = new FakeDevbookReferenceResolver();
        devbook.Targets["backlog"] = [new DevbookReferenceTarget(".domain/tasks/domain.md", "Tasks domain", "domain", 0, null)];
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);

        // What the open picker was offered is what the write is measured against.
        Assert.Single(host.State.DevbookTargetsFor(row));

        await host.State.AddDevbookReferenceAsync(row, "domain/tasks/domain.md#task");

        Assert.Equal([".domain/tasks/domain.md#task"], row.DevbookReferences);
    }

    /// <summary>A path typed under the architecture folder's earlier name is the page the
    /// repository lists under its own.</summary>
    [Fact]
    public async Task A_typed_arc42_path_is_stored_as_the_architecture_page_the_repository_has()
    {
        var devbook = new FakeDevbookReferenceResolver();
        devbook.Targets["backlog"] = [new DevbookReferenceTarget(".devbook/architecture/09-decisions.md", "Decisions", "arc42", 0, null)];
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        Assert.Single(host.State.DevbookTargetsFor(row));

        await host.State.AddDevbookReferenceAsync(row, "arc42/09-decisions.md");

        Assert.Equal([".devbook/architecture/09-decisions.md"], row.DevbookReferences);
    }

    /// <summary>A reference stored before the folder was renamed names the same page, so
    /// adding that page again leaves one chip.</summary>
    [Fact]
    public async Task A_page_held_under_the_folder_s_earlier_name_is_not_added_twice()
    {
        var devbook = new FakeDevbookReferenceResolver();
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.AddDevbookReferenceAsync(row, ".devbook/arc42/09-decisions.md");

        await host.State.AddDevbookReferenceAsync(row, ".devbook/architecture/09-decisions.md");

        Assert.Equal([".devbook/arc42/09-decisions.md"], row.DevbookReferences);
    }

    /// <summary>With nothing listed — a devbook still being read — the screen
    /// leaves the typed path alone, and the module's own rule stores a path whose
    /// first folder is a devbook area under <c>.devbook/</c>; one that is not is
    /// stored exactly as typed.</summary>
    [Theory]
    [InlineData("arc42/09-decisions.md#storage", ".devbook/arc42/09-decisions.md#storage")]
    [InlineData(".devbook/tech/shared.md", ".devbook/tech/shared.md")]
    [InlineData("docs/handbook.md", "docs/handbook.md")]
    public async Task With_nothing_listed_an_area_path_is_stored_under_the_devbook_root(string typed, string stored)
    {
        var devbook = new FakeDevbookReferenceResolver();
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);

        Assert.Equal(typed, host.State.NormalizeDevbookReference(row, typed));

        await host.State.AddDevbookReferenceAsync(row, typed);

        Assert.Equal([stored], row.DevbookReferences);
    }

    // --- Writes that overlap ------------------------------------------------------

    /// <summary>
    /// Two picks in quick succession both land. Each write used to be the list the
    /// row had plus the pick, and the row only learned of a write once it had
    /// landed — so a second pick made while the first was saving was computed from
    /// the list without the first, and its save put that list back.
    /// </summary>
    [Fact]
    public async Task Two_overlapping_additions_both_land()
    {
        var devbook = new FakeDevbookReferenceResolver();
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);

        await Task.WhenAll(
            host.State.AddDevbookReferenceAsync(row, TaskChapter),
            host.State.AddDevbookReferenceAsync(row, TasksPage));

        Assert.Equal([TaskChapter, TasksPage], row.DevbookReferences);

        var stored = (await host.EntriesElsewhere().ListAsync(TestContext.Current.CancellationToken)).Single(entry => entry.Id == row.Id);
        Assert.Equal([TaskChapter, TasksPage], stored.DevbookReferences);
    }

    [Fact]
    public async Task An_addition_and_a_removal_that_overlap_both_land()
    {
        var devbook = new FakeDevbookReferenceResolver();
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);
        await host.State.SetDevbookReferencesAsync(row, [TaskChapter]);

        await Task.WhenAll(
            host.State.AddDevbookReferenceAsync(row, TasksPage),
            host.State.RemoveDevbookReferenceAsync(row, TaskChapter));

        Assert.Equal([TasksPage], row.DevbookReferences);
    }

    /// <summary>The picker hands back the whole list it holds, which after a re-render
    /// is the row's list from before a pick still saving. What the pane writes is
    /// what changed in it — the pick — so the save in flight is not undone.</summary>
    [Fact]
    public async Task A_pick_made_while_the_last_one_is_saving_keeps_both()
    {
        var devbook = new FakeDevbookReferenceResolver();
        devbook.Targets["backlog"] = TasksTargets;
        using var host = await TasksPaneHost.CreateAsync(devbook, Repositories);
        var row = await host.WriteEntryAsync(Entry);

        var pane = host.Render();
        await OpenPickerAsync(pane);

        // The first pick is still on its way to the store when the second is made
        // from the list the picker was drawn with.
        var first = host.State.AddDevbookReferenceAsync(row, TasksPage);
        await pane.FindAll("[data-testid='entry-devbook-select'] [role='option']")
            .Single(option => option.QuerySelector(".tag-select__option-label")!.TextContent == "Task")
            .ClickAsync(new());
        await first;

        pane.WaitForAssertion(() => Assert.Equal([TasksPage, TaskChapter], row.DevbookReferences));
    }

    /// <summary>The body asks the shell for the image source of the repository the
    /// open entry's references resolve against, on every render, so opening an entry
    /// from another repository points the cascade at that one with nothing remounted.</summary>
    [Fact]
    public async Task The_body_asks_for_the_open_entry_s_repository_s_images()
    {
        using var host = await TasksPaneHost.CreateAsync(new FakeDevbookReferenceResolver(), Repositories);
        var first = await host.WriteEntryAsync("# In backlog\n`task` `repo:backlog`\n\n![Cart](scenario:place-an-order#cart-filled)\n");
        var second = await host.WriteEntryAsync("# In docs\n`task` `repo:docs`\n\n![Cart](scenario:place-an-order#cart-filled)\n");

        var asked = new List<string?>();
        var pane = host.Context.Render<TasksPane>(parameters => parameters
            .Add(p => p.DevbookImagesFor, alias => { asked.Add(alias); return null; }));

        await host.OpenAsync(first);
        pane.WaitForAssertion(() => Assert.Equal("backlog", asked.LastOrDefault()));

        await host.OpenAsync(second);
        pane.WaitForAssertion(() => Assert.Equal("docs", asked.LastOrDefault()));
    }
}
