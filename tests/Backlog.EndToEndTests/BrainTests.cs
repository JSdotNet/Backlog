using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests;

/// <summary>
/// The Brain's core path on the desktop harness, end to end: first use and Create
/// conventions, Brain scope narrowing, the pane's areas, Capture, To Brain, a
/// <c>repo:</c> link and a task followed out of it, and the scope surviving a restart. Each test proves
/// the requirements under <c>.devbook/domain/brain/requirements.md</c> and
/// <c>.devbook/domain/inbox/requirements.md#route-to-brain</c> that list it.
///
/// <para>Every test brings its own Brain folder under the temp folder, outside every
/// repository, and puts the harness's setting back afterwards
/// (<see cref="BrainScenario"/>). They share one harness and its remembered scope, so
/// they run one at a time and apart from the other end-to-end tests.</para>
/// </summary>
[Collection(BrainCollection.Name)]
public sealed class BrainTests
{
    private const string ScopeAdr = ".devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md";

    /// <summary>A sentence of ADR 0092, so the pane is known to show that chapter.</summary>
    private const string ScopeAdrSentence = "Links run from the Brain into a repository, never back";

    /// <summary>The repository behind the <c>backlog</c> chip.</summary>
    private const string BacklogRepository = "JSdotNet/Backlog";

    private static readonly string[] ParaFolders = ["_inbox", "projects", "areas", "resources", "someday", "archive"];

    /// <summary>
    /// First use: with no folder set the chip reads <i>Set up your Brain</i>, still
    /// scopes, and the Brain window asks for a folder. A folder typed into the Brain card
    /// is kept in the app's settings and stays empty; Create conventions then
    /// scaffolds it, and the chip reads <i>Brain</i>.
    /// </summary>
    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task First_use_asks_for_a_folder_and_create_conventions_scaffolds_it()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("first-use", cancellationToken);
        var desktop = scenario.Desktop;

        await desktop.OpenBrainCardAsync();
        await desktop.SetBrainFolderAsync("");

        await desktop.ShowAllTasksAsync();
        await desktop.ClearScopeAsync();
        await Expect(desktop.BrainChip).ToHaveTextAsync("Set up your Brain");
        await desktop.PressScopeChipAsync(desktop.BrainChip);
        await desktop.ShowBrainAsync();
        await Expect(desktop.Page.GetByTestId("devbook-brain-first-use")).ToBeVisibleAsync();
        await Expect(desktop.Page.GetByTestId("devbook-brain-set-up")).ToHaveAttributeAsync("href", "settings/storage#brain-folder");
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "first-use-pane-asks-for-a-folder");

        await scenario.UseFolderAsync();
        Assert.Empty(Directory.EnumerateFileSystemEntries(scenario.Folder));
        var rows = await desktop.BrainCardRowsAsync();
        Assert.Contains("The search database is built in this app's storage and never synced.", rows, StringComparison.Ordinal);
        Assert.Contains("CONVENTIONS.md missing", rows, StringComparison.Ordinal);
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "card-folder-picked-and-still-empty");

        var written = await desktop.CreateConventionsAsync();
        Assert.Contains("README.md", written, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(scenario.Folder, "README.md")));
        Assert.True(File.Exists(Path.Combine(scenario.Folder, "CONVENTIONS.md")));
        Assert.Contains("index: root", await File.ReadAllTextAsync(Path.Combine(scenario.Folder, "README.md"), cancellationToken), StringComparison.Ordinal);
        Assert.All(ParaFolders, folder => Assert.True(Directory.Exists(Path.Combine(scenario.Folder, folder)), $"{folder} was not scaffolded"));
        Assert.Empty(Directory.EnumerateFiles(scenario.Folder, "*.db*", SearchOption.AllDirectories));
        await Expect(desktop.CreateConventionsButton).ToHaveCountAsync(0);
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "card-after-create-conventions");

        await desktop.ShowAllTasksAsync();
        await Expect(desktop.BrainChip).ToHaveTextAsync("Brain");
    }

    /// <summary>
    /// The Brain set up from its own tab, with the main window in another: Settings opens in
    /// the main window's tab, the Brain's tab goes on asking and says where Settings is, and the
    /// folder set there shows in it without a reload.
    /// </summary>
    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task The_Brain_set_up_in_a_browser()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("set-up-from-its-tab", cancellationToken);
        var main = scenario.Desktop;
        await main.OpenBrainCardAsync();
        await main.SetBrainFolderAsync("");
        await main.ShowTasksAsync();

        var brain = main.InTab(await main.Page.Context.NewPageAsync());
        await brain.ShowBrainAsync();
        var firstUse = brain.Page.GetByTestId("devbook-brain-first-use");
        var toast = brain.Page.GetByTestId("surface-window-main-window");
        await Expect(firstUse).ToBeVisibleAsync();
        await brain.WaitUntilInteractiveAsync();
        await brain.Page.EvaluateAsync("() => { window.__sameLoad = true; }");
        await brain.Page.GetByTestId("devbook-brain-set-up").ClickAsync();

        await Expect(toast).ToContainTextAsync("Settings opened in the main window.");
        await Expect(firstUse).ToBeVisibleAsync();
        await AssertStillTheBrainWindowAsync();
        await scenario.Evidence.ScreenshotAsync(brain.Page, "brain-says-where-settings-is");

        await Expect(main.SettingsMenuLink("storage")).ToHaveAttributeAsync("aria-current", "page", new() { Timeout = 30_000 });
        await Expect(main.Page.GetByTestId("brain-folder-card")).ToBeVisibleAsync();
        Assert.Equal("settings/storage#brain-folder", main.Address);
        await scenario.Evidence.ScreenshotAsync(main.Page, "main-window-on-the-brain-card");

        await main.SetBrainFolderAsync(scenario.Folder);
        await main.CreateConventionsAsync();

        await Expect(brain.BrainAreaTabs.First).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Expect(firstUse).ToHaveCountAsync(0);
        await AssertStillTheBrainWindowAsync();
        await scenario.Evidence.ScreenshotAsync(brain.Page, "brain-shows-its-areas");

        async Task AssertStillTheBrainWindowAsync()
        {
            Assert.Equal("window/brain", brain.Address);
            Assert.True(await brain.Page.EvaluateAsync<bool>("() => window.__sameLoad === true"), "The Brain's tab was loaded again.");
            await Expect(brain.Page.Locator(".shell--settings")).ToHaveCountAsync(0);
            await Expect(brain.Page.GetByTestId("workspace-navigation")).ToHaveCountAsync(0);
        }
    }

    /// <summary>
    /// The Brain chip leads the scope, its ↗ beside it, behind a divider. Pressed alone it lists only
    /// rows no listed repository claims; Ctrl-pressed beside <c>backlog</c> it keeps
    /// both, with <c>backlog</c> the anchor; pressed without a modifier it is alone
    /// again.
    /// </summary>
    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task The_brain_chip_narrows_the_tasks_to_those_filed_against_no_repository()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("scope", cancellationToken);
        await scenario.FileTasksAsync(1, repository: null, cancellationToken);
        await scenario.FileTasksAsync(1, BacklogRepository, cancellationToken);
        var desktop = scenario.Desktop;
        await scenario.UseFolderAsync();
        await desktop.CreateConventionsAsync();

        await desktop.ShowAllTasksAsync();
        await desktop.ClearScopeAsync();

        var order = await desktop.Page.Locator(".app-header__repository-scope > *").EvaluateAllAsync<string[]>(
            "nodes => nodes.map(n => n.dataset.testid ?? n.className)");
        Assert.Equal("brain-scope-option", order[0]);
        Assert.Equal("brain-window-button", order[1]);
        Assert.Equal("brain-scope-divider", order[2]);
        Assert.All(order.Skip(3), testId => Assert.Equal("repository-filter-option", testId));

        var everything = await desktop.TaskIdsAsync();

        await desktop.PressScopeChipAsync(desktop.BrainChip);
        var brain = await desktop.TaskIdsAsync();
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "brain-alone");

        await desktop.PressScopeChipAsync(desktop.RepositoryChip("backlog"));
        await Expect(desktop.BrainChip).ToHaveAttributeAsync("aria-pressed", "false");
        var backlog = await desktop.TaskIdsAsync();

        await desktop.PressScopeChipAsync(desktop.BrainChip, ctrl: true);
        await Expect(desktop.RepositoryChip("backlog")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(desktop.RepositoryChip("backlog")).ToHaveAttributeAsync("aria-current", "true");
        var both = await desktop.TaskIdsAsync();
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "backlog-and-brain");

        Assert.NotEmpty(brain);
        Assert.NotEmpty(backlog);
        Assert.True(brain.Count < everything.Count, $"Brain alone listed {brain.Count} of {everything.Count} rows.");
        Assert.Empty(brain.Intersect(backlog));
        Assert.True(brain.IsSubsetOf(both) && backlog.IsSubsetOf(both), "Brain beside backlog did not keep the rows of both.");

        // A plain press on a pressed-beside chip makes it the only one.
        await desktop.BrainChip.ClickAsync();
        await Interactive.EventuallyAsync(
            async () => await desktop.RepositoryChip("backlog").GetAttributeAsync("aria-pressed") == "false"
                        && await desktop.BrainChip.GetAttributeAsync("aria-pressed") == "true",
            TimeSpan.FromSeconds(15),
            "a plain press to leave Brain alone");
    }

    /// <summary>
    /// The pane in the Brain window shows the Brain with its badge and path, the tabs
    /// are the areas <c>CONVENTIONS.md</c> declares in their order, and the journal
    /// lists and opens its newest entry first; in a Devbook window, a repository picked
    /// puts the pane on that repository's devbook.
    /// </summary>
    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task The_pane_shows_the_declared_areas_and_the_journal_newest_first()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("areas", cancellationToken);
        var desktop = scenario.Desktop;
        scenario.Write("CONVENTIONS.md", """
            # Conventions

            ## Areas

            | Area | Folder | Holds |
            |---|---|---|
            | Inbox | `_inbox` | Notes not yet filed. |
            | Work | `work` | The work. |
            | Home life | `home` | Everything else. |
            | Journal | `journal` | Dated entries. |
            """);
        scenario.Write("work/plan.md", "# Plan\n\nThe plan.\n");
        foreach (var day in new[] { "2026-09-30", "2026-10-01", "2026-10-13" })
        {
            scenario.Write($"journal/{day}.md", $"# {day}\n\nEntry for {day}.\n");
        }

        await scenario.UseFolderAsync();
        await desktop.ShowBrainAsync();

        await Expect(desktop.BrainBadge).ToHaveTextAsync("Brain");
        await Expect(desktop.Page.GetByTestId("devbook-brain-path")).ToHaveTextAsync(scenario.Folder);
        await Expect(desktop.BrainAreaTabs).ToHaveTextAsync(["Inbox", "Work", "Home life", "Journal"]);
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "declared-areas");

        await desktop.OpenAreaAsync("Journal");
        await Interactive.EventuallyAsync(
            async () => (await desktop.AreaFilesAsync()).Count == 3,
            TimeSpan.FromSeconds(15),
            "the journal's three entries");
        Assert.Equal(["2026 10 13", "2026 10 01", "2026 09 30"], await desktop.AreaFilesAsync());
        await Expect(desktop.BrainNote("2026-10-13")).ToBeVisibleAsync();
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "journal-newest-first");

        await desktop.ShowDevbookAsync("backlog");
        await Expect(desktop.BrainBadge).ToHaveCountAsync(0);
        await Expect(desktop.DevbookPane.GetByRole(AriaRole.Tab, new LocatorGetByRoleOptions { Name = "Architecture", Exact = true })).ToBeVisibleAsync();
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "backlog-picked-shows-its-devbook");
    }

    /// <summary>
    /// Capture from the pane writes a note into the Brain's inbox area with its
    /// title, its body and one <c>meta</c> block, opens it, and a fence typed into
    /// the body stays text.
    /// </summary>
    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task Capture_writes_a_note_into_the_inbox_area_and_typed_structure_stays_text()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("capture", cancellationToken);
        var desktop = scenario.Desktop;
        await scenario.UseFolderAsync();
        await desktop.CreateConventionsAsync();

        await desktop.ShowBrainAsync();
        await Expect(desktop.BrainBadge).ToBeVisibleAsync();

        // A week-old note heads the clarify queue, so the queue shows the capture
        // only because the pane picked it, not because it is the first row.
        const string earlier = "an-earlier-thought.md";
        scenario.Write($"_inbox/{earlier}", "# An earlier thought\n\n```meta\ntype: note\nstatus: draft\nsource: manual\n```\n\nWaiting since last week.\n");
        File.SetLastWriteTime(Path.Combine(scenario.Folder, "_inbox", earlier), DateTime.Now.AddDays(-7));

        var title = $"Ideas for the sync {scenario.Token}";
        await desktop.CaptureIntoBrainAsync(title, "Batch the pulls.\n```meta\ntype: not-a-note\n```");

        var note = Assert.Single(scenario.NotesIn("_inbox"), path => Path.GetFileName(path) != earlier);
        await Expect(desktop.InboxQueueNotePath).ToHaveTextAsync($"_inbox/{Path.GetFileName(note)}");
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "captured-note-open");

        var text = await File.ReadAllTextAsync(note, cancellationToken);
        Assert.StartsWith($"# {title}", text, StringComparison.Ordinal);
        Assert.Contains("Batch the pulls.", text, StringComparison.Ordinal);
        var fences = text.Split('\n').Count(line => line.TrimEnd('\r') == "```meta");
        Assert.Equal(1, fences);
        Assert.Contains("type: not-a-note", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// An item captured in the desktop Inbox and routed To Brain becomes a note in
    /// the Brain's inbox area with its title, and the Inbox says where it went.
    /// </summary>
    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task To_brain_writes_an_inbox_item_as_a_note_in_the_inbox_area()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("to-brain", cancellationToken);
        var desktop = scenario.Desktop;
        await scenario.UseFolderAsync();
        await desktop.CreateConventionsAsync();

        var title = $"Standup {scenario.Token}";
        await desktop.CaptureIntoInboxAsync(title);
        await desktop.OpenInboxItemAsync(title);
        var said = await desktop.RouteOpenItemToBrainAsync();
        Assert.Contains(title, said, StringComparison.Ordinal);
        Assert.Contains("_inbox/", said, StringComparison.Ordinal);
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "routed-to-brain");

        var note = Assert.Single(scenario.NotesIn("_inbox"));
        Assert.StartsWith($"# {title}", await File.ReadAllTextAsync(note, cancellationToken), StringComparison.Ordinal);
    }

    /// <summary>
    /// A note's gold <c>repo:backlog/…</c> chip opens that chapter of <c>backlog</c>'s
    /// devbook in a new Devbook tab at every press, and the Brain's tab stays on the note.
    /// </summary>
    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task A_repo_link_opens_the_repository_chapter_and_the_brain_stays_on_its_note()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("repo-link", cancellationToken);
        var brain = scenario.Desktop;
        scenario.Write("CONVENTIONS.md", "# Conventions\n\n## Areas\n\n| Area | Folder | Holds |\n|---|---|---|\n| Work | `work` | The work. |\n");
        scenario.Write("work/plan.md", $"# Plan\n\nSee [the scope decision](repo:backlog/{ScopeAdr}).\n");

        await scenario.UseFolderAsync();
        await brain.ShowBrainAsync();
        await brain.OpenAreaAsync("Work");
        await Expect(brain.BrainNote("Plan")).ToBeVisibleAsync();
        await Expect(brain.Page.GetByTestId("brain-repo-link")).ToHaveAttributeAsync("data-resolved", "true");
        await scenario.Evidence.ScreenshotAsync(brain.Page, "note-with-gold-chip");

        var devbook = await brain.FollowRepoLinkAsync();
        await devbook.ExpectArchitectureChapterStaysOnAsync(ScopeAdrSentence);
        await Expect(devbook.BrainBadge).ToHaveCountAsync(0);
        await scenario.Evidence.ScreenshotAsync(devbook.Page, "repository-chapter-in-its-own-tab");

        await Expect(brain.BrainNote("Plan")).ToBeVisibleAsync();
        await Expect(brain.BrainBadge).ToHaveTextAsync("Brain");
        await scenario.Evidence.ScreenshotAsync(brain.Page, "brain-stayed");

        var second = await brain.FollowRepoLinkAsync();
        await second.ExpectArchitectureChapterStaysOnAsync(ScopeAdrSentence);
        Assert.Equal(3, brain.Page.Context.Pages.Count);
    }

    /// <summary>
    /// A task named by a Brain note, followed in the Brain's tab while the main window's tab is
    /// on Settings: that tab goes back to the backlog with the task open, and the Brain's tab
    /// stays on its note and says where the task is.
    /// </summary>
    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task A_task_followed_from_the_brain_shows_in_the_main_window_and_the_brain_tab_says_so()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("task-link", cancellationToken);
        await scenario.FileTasksAsync(1, repository: null, cancellationToken);
        var main = scenario.Desktop;
        await scenario.UseFolderAsync();
        await main.ShowAllTasksAsync();
        await main.ClearScopeAsync();
        var task = (await main.TaskIdsAsync()).First();
        scenario.Write("CONVENTIONS.md", "# Conventions\n\n## Areas\n\n| Area | Folder | Holds |\n|---|---|---|\n| Work | `work` | The work. |\n");
        scenario.Write("work/plan.md", $"# Plan\n\n```meta\ntasks: [{task}]\n```\n\nThe plan.\n");
        await main.OpenSettingsAsync("storage");

        var brain = main.InTab(await main.Page.Context.NewPageAsync());
        await brain.ShowBrainAsync();
        await brain.OpenAreaAsync("Work");
        await Expect(brain.BrainNote("Plan")).ToBeVisibleAsync();
        var chip = brain.DevbookPane.Locator("[data-testid='brain-note-task'] button").First;
        await Interactive.ClickAsync(chip, brain.Page.GetByTestId("surface-window-main-window"));

        await Expect(brain.Page.GetByTestId("surface-window-main-window")).ToContainTextAsync("Shown in the main window.");
        await Expect(brain.BrainNote("Plan")).ToBeVisibleAsync();
        await scenario.Evidence.ScreenshotAsync(brain.Page, "brain-says-where-the-task-is");
        await Expect(main.Page.Locator($".task-item--selected[data-task-id='{task}'], .task-item--selected [data-task-id='{task}'], [data-task-id='{task}'] .task-item--selected").First)
            .ToBeVisibleAsync(new() { Timeout = 30_000 });
        await scenario.Evidence.ScreenshotAsync(main.Page, "main-window-on-the-task");
    }

    /// <summary>
    /// The Brain's one tab: asked for again it comes back as the reader left it, or on
    /// the note asked for, and no further tab opens. A tab that shows another surface by
    /// then stays as it is, and the Brain opens in a new one. The header's Brain button does the
    /// asking; no button asks for a note, so that one is the script
    /// <c>BrowserTabShellWindows</c> calls. That the browser brings the tab forward is not proved here.
    /// </summary>
    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task In_a_browser()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("one-tab", cancellationToken);
        var desktop = scenario.Desktop;
        scenario.Write("CONVENTIONS.md", "# Conventions\n\n## Areas\n\n| Area | Folder | Holds |\n|---|---|---|\n| Work | `work` | The work. |\n| Home | `home` | The rest. |\n");
        scenario.Write("work/plan.md", "# Plan\n\nThe plan.\n");
        scenario.Write("work/retro.md", "# Retro\n\nThe retro.\n");
        scenario.Write("home/garden.md", "# Garden\n\nThe garden.\n");
        await scenario.UseFolderAsync();
        await desktop.ShowAllTasksAsync();
        Assert.Single(desktop.Page.Context.Pages);

        var brain = await desktop.OpenFromHeaderAsync(desktop.BrainButton, "brain");
        var tab = brain.Page;
        await Expect(brain.BrainBadge).ToHaveTextAsync("Brain");
        await brain.OpenAreaAsync("Home");
        await Expect(brain.BrainNote("Garden")).ToBeVisibleAsync();
        await tab.EvaluateAsync("() => { window.__sameLoad = true; }");

        await desktop.BrainButton.ClickAsync();
        await Task.Delay(1_000, cancellationToken); // a third tab, or a reload, would have begun by now
        Assert.Equal(2, desktop.Page.Context.Pages.Count);
        Assert.True(await tab.EvaluateAsync<bool>("() => window.__sameLoad === true"), "The Brain's tab was loaded again.");
        await Expect(brain.BrainNote("Garden")).ToBeVisibleAsync();
        await scenario.Evidence.ScreenshotAsync(tab, "asked-again-keeps-the-note");

        Assert.True(await desktop.Page.EvaluateAsync<bool>("() => window.backlogShellWindow.openNamed('/window/brain?chapter=work/retro.md', 'backlog-brain', true)"));
        // Not the note an area opens on by itself, so only the address can have picked it.
        await Expect(brain.BrainNote("Retro")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        Assert.Equal(2, desktop.Page.Context.Pages.Count);
        await scenario.Evidence.ScreenshotAsync(tab, "asked-again-on-a-note");

        await brain.ShowDevbookAsync("backlog");
        var again = await desktop.OpenFromHeaderAsync(desktop.BrainButton, "brain");
        await Expect(again.BrainBadge).ToHaveTextAsync("Brain");
        Assert.Equal(3, desktop.Page.Context.Pages.Count);
        await Expect(brain.BrainBadge).ToHaveCountAsync(0);
        await Expect(brain.DevbookPane).ToBeVisibleAsync();
    }

    /// <summary>
    /// Work is untouched by the windows its header opens: two Devbook windows and the Brain's
    /// one, each opened, used and closed, and the Tasks view keeps its open entry, its scroll
    /// position, its scope and filters, in the page and the list it was drawn in.
    /// Scenario: The Brain window opens, and The Brain window closes — in browser tabs.
    /// </summary>
    [Fact(Timeout = 10 * 60 * 1000)]
    public async Task A_Devbook_window_and_the_Brain_window_open_and_close()
    {
        // Given: the Tasks view scoped to a repository, an entry open and the list scrolled.
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("work-stays", cancellationToken);
        await scenario.FileTasksAsync(30, BacklogRepository, cancellationToken); // more rows than the 900 px viewport shows
        scenario.Write("CONVENTIONS.md", "# Conventions\n\n## Areas\n\n| Area | Folder | Holds |\n|---|---|---|\n| Work | `work` | The work. |\n");
        scenario.Write("work/plan.md", "# Plan\n\nThe plan.\n");
        var main = scenario.Desktop;
        await scenario.UseFolderAsync();
        await main.ShowAllTasksAsync();
        await main.ClearScopeAsync();
        await main.PressScopeChipAsync(main.RepositoryChip("backlog"));
        var ids = await main.TaskIdsAsync();
        await main.OpenTaskByIdAsync(ids.First());
        Assert.Equal(150, await main.MarkWorkAsync(150));
        await Task.Delay(1_000, cancellationToken); // a render still on its way would move the list
        var before = await main.WorkStateAsync();
        await scenario.Evidence.WriteAsync("work-before.json", before);
        await scenario.Evidence.ScreenshotAsync(main.Page, "work-before");

        // When: two Devbook windows and the Brain window open, are used, and close.
        var first = await main.OpenFromHeaderAsync(main.DevbookButton, "devbook");
        await Expect(first.Page.GetByTestId("surface-window-ask")).ToBeVisibleAsync();
        var second = await main.OpenFromHeaderAsync(main.DevbookButton, "devbook");
        await Expect(second.Page.GetByTestId("surface-window-ask")).ToBeVisibleAsync();
        await scenario.Evidence.ScreenshotAsync(second.Page, "devbook-window-with-nothing-chosen");
        await StaysAsync("work-with-two-devbook-windows");
        await second.PressScopeChipAsync(second.Page.GetByTestId("surface-window-scope-option").First);
        await second.DevbookPane.WaitForAsync();
        await StaysAsync("work-with-a-repository-chosen-in-one");
        var brain = await main.OpenFromHeaderAsync(main.BrainButton, "brain");
        await Expect(brain.BrainNote("Plan")).ToBeVisibleAsync();
        await Expect(main.BrainButton).ToHaveAttributeAsync("title", "Show the Brain window", new() { Timeout = 30_000 });
        await Expect(main.BrainButton).ToHaveAttributeAsync("aria-label", "Show the Brain window");
        await scenario.Evidence.ScreenshotAsync(brain.Page, "brain-window");
        Assert.Equal(4, main.Page.Context.Pages.Count);
        await StaysAsync("work-with-the-brain-window-too");

        await first.Page.CloseAsync();
        await second.Page.CloseAsync();
        await brain.Page.CloseAsync();
        await Expect(main.BrainButton).ToHaveAttributeAsync("title", "Open the Brain", new() { Timeout = 30_000 });
        await Expect(main.BrainButton).ToHaveAttributeAsync("aria-label", "Open the Brain");
        await Task.Delay(1_000, cancellationToken); // what closing would undo has begun by now

        // Then
        await StaysAsync("work-with-the-windows-closed");
        Assert.Single(main.Page.Context.Pages);

        async Task StaysAsync(string step)
        {
            var now = await main.WorkStateAsync();
            await scenario.Evidence.WriteAsync($"{step}.json", now);
            await scenario.Evidence.ScreenshotAsync(main.Page, step);
            Assert.Equal(before, now);
        }
    }

    /// <summary>
    /// The scope comes back after the harness restarts: Brain pressed first and
    /// <c>backlog</c> Ctrl-pressed beside it reopen as both pressed with the Brain
    /// the anchor.
    /// </summary>
    [Fact(Timeout = 15 * 60 * 1000)]
    public async Task The_scope_survives_a_restart_with_the_brain_as_its_anchor()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scenario = await BrainScenario.OpenAsync("restart", cancellationToken);
        var desktop = scenario.Desktop;
        await scenario.UseFolderAsync();
        await desktop.CreateConventionsAsync();

        await desktop.ShowAllTasksAsync();
        await desktop.ClearScopeAsync();
        await desktop.PressScopeChipAsync(desktop.BrainChip);
        await desktop.PressScopeChipAsync(desktop.RepositoryChip("backlog"), ctrl: true);
        await Expect(desktop.BrainChip).ToHaveAttributeAsync("aria-current", "true");
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "before-restart");

        await scenario.AppHost.StopAsync(DesktopHarness.Resource, cancellationToken);
        await scenario.AppHost.StartAsync(DesktopHarness.Resource, cancellationToken);
        await scenario.ReopenAsync(cancellationToken);
        desktop = scenario.Desktop;

        await desktop.ShowTasksAsync();
        await Expect(desktop.BrainChip).ToHaveAttributeAsync("aria-pressed", "true", new() { Timeout = 30_000 });
        await Expect(desktop.BrainChip).ToHaveAttributeAsync("aria-current", "true");
        await Expect(desktop.RepositoryChip("backlog")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(desktop.RepositoryChip("backlog")).Not.ToHaveAttributeAsync("aria-current", "true");
        await scenario.Evidence.ScreenshotAsync(desktop.Page, "after-restart");
    }
}

/// <summary>The Brain tests share the harness's Brain setting and its remembered
/// scope, so they run one at a time and never beside another test class.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class BrainCollection
{
    public const string Name = "Brain on the desktop harness";
}
