using System.Text.Json.Nodes;
using Backlog.Desktop.UI.Shell;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.FileSystem.Chapters;
using Backlog.Modules.Repositories.GitHub;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.FileSystem;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.UI.Components.Diagrams.C4;
using Backlog.UI.Components.Layout;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A window on the Devbook as it is registered: the repository it asks for and shows, and
/// that it reads no task (local ADR 0098 §6 and §9). The real pane is drawn; the surface it
/// turns into and out of is this test's own and draws the window's task list.
/// </summary>
public sealed class DevbookWindowTests
{
    private const string WindowKey = "window-1";
    private const string BuildingBlocks = ".devbook/architecture/05-building-block-view.md";
    /// <summary>As a window reports it: by the area's key, whichever folder the repository has.</summary>
    private const string ReportedBuildingBlocks = ".arc42/05-building-block-view.md";
    private const string ReportedIntroduction = ".arc42/01-introduction-and-goals.md";
    private const string Capture = ".devbook/domain/tasks/features.md#capture";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_window_opened_on_no_repository()
    {
        await using var host = new Host();
        host.Navigation.SetRepositoryScope(["docs"]);

        var window = host.Render("devbook");

        Assert.Equal("Pick a repository to open its Devbook.", Ask(window));
        Assert.Empty(window.FindComponents<DevbookPane>());
        Assert.Empty(Pressed(window));
        Assert.Equal(("devbook", ""), host.Windows.LastShowing);
    }

    [Fact]
    public async Task A_chapter_named_without_its_repository()
    {
        await using var host = new Host();
        var window = host.Render("devbook", $"?chapter={Uri.EscapeDataString(BuildingBlocks)}");
        Assert.NotNull(Ask(window));

        await PressAsync(window, "docs");

        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);
        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=docs");
    }

    [Fact]
    public async Task No_repository_to_pick()
    {
        await using var host = new Host(repositories: []);

        var window = host.Render("devbook");

        Assert.Equal("No repository is configured yet.", Ask(window));
        Assert.Empty(Chips(window));
    }

    [Fact]
    public async Task Every_repository_archived_and_hidden_is_said_as_that()
    {
        await using var host = new Host();
        foreach (var alias in new[] { "web", "backlog" }) Archive(host, alias);

        // The app keeps the last one active; a registry edited or merged elsewhere need not.
        var registry = JsonNode.Parse(await File.ReadAllTextAsync(host.Settings.RegistryPath, TestContext.Current.CancellationToken))!;
        foreach (var repository in registry["repositories"]!.AsArray()) repository!["archived"] = true;
        await File.WriteAllTextAsync(host.Settings.RegistryPath, registry.ToJsonString(), TestContext.Current.CancellationToken);
        host.Settings.Reload();
        Assert.All(host.Settings.Current.Repositories, repository => Assert.True(repository.Archived));

        var window = host.Render("devbook");

        Assert.Equal("Every repository is archived.", Ask(window));
    }

    [Fact]
    public async Task A_registry_that_cannot_be_read_is_not_said_as_none_configured()
    {
        await using var host = new Host(unreadableRegistry: true);

        var window = host.Render("devbook");

        Assert.Equal("The repository list could not be read.", Ask(window));
    }

    [Fact]
    public async Task The_chips_are_the_shown_repositories_in_their_order_without_the_Brain()
    {
        await using var host = new Host();
        Archive(host, "backlog");

        var window = host.Render("devbook");

        Assert.Equal(["web", "docs"], Chips(window));
        Assert.Empty(window.FindAll("[data-testid='surface-window-brain-scope-option']"));
        Assert.Empty(window.FindAll("[data-testid='surface-window-show-in-main']"));
    }

    [Theory]
    [InlineData("docs")]
    [InlineData("JSdotNet/Docs")]
    public async Task A_repository_named_by_the_address(string scope)
    {
        await using var host = new Host();

        var window = host.Render("devbook", $"?scope={Uri.EscapeDataString(scope)}&chapter={Uri.EscapeDataString(BuildingBlocks)}");

        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);
        Assert.Equal(["docs"], Pressed(window));
    }

    [Fact]
    public async Task Another_repository_pressed()
    {
        await using var host = new Host();
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);

        await PressAsync(window, "backlog");

        Assert.Equal(["backlog"], Pressed(window));
        Assert.Equal("backlog", ShownRepository(window));
        await ArchitectureIsReadAsync(window, "backlog");
        AssertReports(window, host, "devbook", $"chapter={ReportedIntroduction};scope=backlog");
    }

    /// <summary>The picture stays behind the document, so the folder alone would reopen on
    /// another page than the one shown.</summary>
    [Fact]
    public async Task Another_repository_pressed_from_a_chapter_beside_a_model_is_reported_by_the_chapter_shown()
    {
        await using var host = new Host();
        host.WriteModel("docs");
        host.WriteModel("backlog");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);

        await PressAsync(window, "backlog");

        await ArchitectureIsReadAsync(window, "backlog");
        Assert.Contains("Introduction", ChapterText(window), StringComparison.Ordinal);
        AssertReports(window, host, "devbook", $"chapter={ReportedIntroduction};scope=backlog");
    }

    /// <summary>Another alias of one clone keeps the open chapter, unless it is being edited.</summary>
    [Theory]
    [InlineData(false, ReportedBuildingBlocks)]
    [InlineData(true, ReportedIntroduction)]
    public async Task Another_alias_of_the_same_clone_pressed_is_reported_by_the_chapter_shown(bool editing, string reported)
    {
        await using var host = new Host();
        host.ShareClone("docs", "backlog");
        host.TurnEditingOn();
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);
        if (editing) await PressTabAsync(window, "[data-testid='arc42-chapter-file-edit']");

        await PressAsync(window, "backlog");

        await ArchitectureIsReadAsync(window, "backlog");
        AssertReports(window, host, "devbook", $"chapter={reported};scope=backlog");
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Fact]
    public async Task Another_repository_pressed_does_not_open_its_chapter_of_the_same_name()
    {
        await using var host = new Host();
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);

        await PressAsync(window, "backlog");

        await ArchitectureIsReadAsync(window, "backlog");
        Assert.Contains("Introduction", ChapterText(window), StringComparison.Ordinal);
        Assert.DoesNotContain("The blocks of", ChapterText(window), StringComparison.Ordinal);
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Fact]
    public async Task A_named_record_stays_open_under_another_alias_of_the_same_clone()
    {
        const string record = ".devbook/architecture/adr/0001-one-store.md";
        await using var host = new Host();
        var docs = host.Settings.Current.Repositories.Single(repository => repository.Alias == "docs");
        var recordFile = Path.Combine(docs.CloneDirectory!, record);
        Directory.CreateDirectory(Path.GetDirectoryName(recordFile)!);
        await File.WriteAllTextAsync(recordFile, "# One store\n\nThe record of docs.\n", TestContext.Current.CancellationToken);
        var mirror = Assert.Single(GitHubSettings.ParseText("mirror = JSdotNet/Mirror").Item1) with
        {
            CloneDirectory = docs.CloneDirectory,
            DevbookFolders = docs.DevbookFolders,
        };
        Assert.IsType<Ok>(host.Settings.AddRepository(mirror).Value);
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(record)}");
        window.WaitForAssertion(() => Assert.Contains("The record of docs.", ChapterText(window), StringComparison.Ordinal), Patience);

        await PressAsync(window, "mirror");

        await ArchitectureIsReadAsync(window, "mirror");
        Assert.Equal(["mirror"], Pressed(window));
        // The header follows the selected chapter at once; its text can lag a re-render behind.
        Assert.Equal("One store", window.FindComponents<FileView>().Single(view => view.Instance.TestId == "arc42-chapter-file").Instance.Name);
        Assert.Contains("The record of docs.", ChapterText(window), StringComparison.Ordinal);
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Theory]
    [MemberData(nameof(TabsWithPages))]
    public async Task Another_repository_pressed_opens_its_start_page(string tab, string page, string start)
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        var window = await OnSecondPageAsync(host, tab, page);

        await PressAsync(window, "backlog");

        AssertReports(window, host, "devbook", $"chapter={start};scope=backlog");
        await ShowsPageAsync(window, "The first page of backlog.");
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Theory]
    [MemberData(nameof(TabsWithPages))]
    public async Task Another_repository_pressed_closes_the_page_of_a_tab_not_on_screen(string tab, string page, string start)
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        var window = await OnSecondPageAsync(host, tab, page);
        await PressTabAsync(window, "#tab-quality");

        await PressAsync(window, "backlog");
        AssertReports(window, host, "devbook", "scope=backlog;tab=quality");
        await PressTabAsync(window, $"[id='tab-{tab}']");

        AssertReports(window, host, "devbook", $"chapter={start};scope=backlog");
        await ShowsPageAsync(window, "The first page of backlog.");
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Theory]
    [InlineData("#tab-domain", "#tab-arc42")]
    [InlineData("[data-testid='devbook-search-toggle']", "[data-testid='devbook-search-toggle']")]
    public async Task Another_repository_pressed_closes_the_architecture_chapter_not_on_screen(string leave, string back)
    {
        await using var host = new Host();
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);
        await PressTabAsync(window, leave);
        window.WaitForAssertion(() => Assert.Empty(window.FindComponents<Arc42DevbookPanel>()), Patience);

        await PressAsync(window, "backlog");
        window.WaitForAssertion(() => Assert.EndsWith("scope=backlog", host.Windows.LastShowing?.Query, StringComparison.Ordinal), Patience);
        await PressTabAsync(window, back);

        await ArchitectureIsReadAsync(window, "backlog");
        await ShowsPageAsync(window, "Introduction", without: "The blocks of");
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Fact]
    public async Task Another_repository_pressed_before_the_first_menu_is_read_drops_the_chapter_asked_for()
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        var held = host.HoldMenuOf("docs");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(".design/interaction-guidelines.md")}");
        Assert.Equal("docs", ShownRepository(window));

        await PressAsync(window, "backlog");

        AssertReports(window, host, "devbook", "chapter=instructions/.github/instructions/first.instructions.md;scope=backlog");
        held.SetResult();
    }

    /// <summary>The start pages of both repositories have one name, so a name alone cannot tell
    /// that the file changed.</summary>
    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Theory]
    [MemberData(nameof(TabsWithAnEditor))]
    public async Task Another_repository_pressed_during_an_edit_saves_it_where_it_was_typed(string tab, string edit, string file)
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        var untouched = host.ReadFile("backlog", file);
        var window = await TypingAsync(host, tab, edit);

        await PressAsync(window, "backlog");

        await ShowsPageAsync(window, "The first page of backlog.");
        await SavedAsync(host, "docs", file, "Typed in docs.");
        Assert.Empty(window.FindAll(Editor));
        Assert.Equal(untouched, host.ReadFile("backlog", file));
    }

    /// <summary>Waits until the file holds the text. Asked again on a clock: the save can land after
    /// the window has drawn for the last time, and a file being replaced cannot be read.</summary>
    private static Task SavedAsync(Host host, string alias, string file, string text) => Polling.WaitUntilAsync(
        () =>
        {
            try
            {
                return Task.FromResult(host.ReadFile(alias, file).Contains(text, StringComparison.Ordinal));
            }
            catch (IOException)
            {
                return Task.FromResult(false);
            }
        },
        () => $"{file} of {alias} was never saved with \"{text}\".",
        Patience);

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Fact]
    public async Task An_architecture_chapter_not_on_screen_stays_open_under_another_alias_of_the_same_clone()
    {
        await using var host = new Host();
        host.ShareClone("docs", "backlog");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);
        await PressTabAsync(window, "#tab-domain");

        await PressAsync(window, "backlog");
        await PressTabAsync(window, "#tab-arc42");

        await ArchitectureIsReadAsync(window, "backlog");
        await ShowsPageAsync(window, "The blocks of docs.");
        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=backlog");
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Theory]
    [MemberData(nameof(TabsWithPages))]
    public async Task Another_alias_of_the_same_clone_pressed_closes_a_page_outside_Architecture(string tab, string page, string start)
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        host.ShareClone("docs", "backlog");
        var window = await OnSecondPageAsync(host, tab, page);

        await PressAsync(window, "backlog");

        AssertReports(window, host, "devbook", $"chapter={start};scope=backlog");
        await ShowsPageAsync(window, "The first page of docs.");
    }

    /// <summary>local ADR 0098 §9</summary>
    [Theory]
    [InlineData(BuildingBlocks, "The blocks of backlog.")]
    [InlineData(".devbook/design/interaction-guidelines.md", "The second page of backlog.")]
    public async Task A_window_asked_for_the_same_chapter_of_another_repository_shows_that_one(string chapter, string text)
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(chapter)}");
        await ShowsPageAsync(window, text.Replace("backlog", "docs", StringComparison.Ordinal));

        await AskAsync(host, Query(("scope", "backlog"), ("chapter", chapter)));

        await ShowsPageAsync(window, text);
        Assert.Equal("backlog", ShownRepository(window));
    }

    /// <summary>local ADR 0098 §9</summary>
    [Fact]
    public async Task A_window_asked_for_the_same_chapter_of_a_repository_whose_menu_is_read_first_shows_that_one()
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        await ShowsPageAsync(window, "The blocks of docs.");
        var held = host.HoldArchitectureOf("backlog");

        await AskAsync(host, Query(("scope", "backlog"), ("chapter", BuildingBlocks)));
        await Polling.WaitUntilAsync(
            () => window.InvokeAsync(() => window.FindComponent<Arc42DevbookPanel>().Instance is { RepositoryAlias: "backlog", SelectedPath: not null }),
            () => "The menu of backlog never named the chapter.");
        held.SetResult();

        await ShowsPageAsync(window, "The blocks of backlog.");
    }

    /// <summary>local ADR 0098 §9</summary>
    [Fact]
    public async Task A_window_asked_from_the_model_for_the_same_chapter_of_a_repository_whose_menu_is_read_first_shows_that_one()
    {
        await using var host = new Host();
        host.WriteModel("docs");
        host.WriteModel("backlog");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        await ShowsPageAsync(window, "The blocks of docs.");
        await PressAsync(window, "[data-testid='arc42-surface-view']", "Containers");
        AssertReports(window, host, "devbook", "chapter=.arc42/workspace.dsl#containers;scope=docs");
        var held = host.HoldArchitectureOf("backlog");

        await AskAsync(host, Query(("scope", "backlog"), ("chapter", BuildingBlocks)));
        await Polling.WaitUntilAsync(
            () => window.InvokeAsync(() => window.FindComponent<Arc42DevbookPanel>().Instance is { RepositoryAlias: "backlog", SelectedPath: not null }),
            () => "The menu of backlog never named the chapter.");
        held.SetResult();

        await ShowsPageAsync(window, "The blocks of backlog.");
    }

    /// <summary>local ADR 0098 §9</summary>
    [Theory]
    [InlineData(BuildingBlocks, "The blocks of docs.", ReportedIntroduction)]
    [InlineData(".devbook/design/interaction-guidelines.md", "The second page of docs.", ".design/color-scheme.md")]
    public async Task A_window_asked_again_for_a_chapter_its_reader_left_by_a_chip_shows_it(string chapter, string text, string start)
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(chapter)}");
        await ShowsPageAsync(window, text);
        await PressAsync(window, "backlog");
        AssertReports(window, host, "devbook", $"chapter={start};scope=backlog");

        await AskAsync(host, Query(("scope", "docs"), ("chapter", chapter)));

        await ShowsPageAsync(window, text);
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Theory]
    [MemberData(nameof(TabsWithPages))]
    public async Task The_first_repository_pressed_again_before_the_second_is_read_shows_a_page(string tab, string page, string start)
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        var window = await OnSecondPageAsync(host, tab, page);
        var held = host.HoldMenuOf("backlog");

        await PressAsync(window, "backlog");
        await PressAsync(window, "docs");

        AssertReports(window, host, "devbook", $"chapter={start};scope=docs");
        await ShowsPageAsync(window, "The first page of docs.");
        held.SetResult();
    }

    /// <summary>Until its menu is read, the pane still holds the first repository's.</summary>
    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Fact]
    public async Task A_tab_pressed_before_the_second_repository_is_read_opens_on_that_ones_start_page()
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        host.WritePage("backlog", "defaults/aardvark.md", "# Aardvark\n\nThe earliest page.\n");
        var window = host.Render("devbook", "?scope=docs");
        await PressTabAsync(window, "#tab-quality");
        AssertReports(window, host, "devbook", "scope=docs;tab=quality");
        var held = host.HoldMenuOf("backlog");

        await PressAsync(window, "backlog");
        await PressTabAsync(window, "[id='tab-review/defaults']");
        held.SetResult();

        AssertReports(window, host, "devbook", "chapter=defaults/aardvark.md;scope=backlog");
        await ShowsPageAsync(window, "The earliest page.");
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Fact]
    public async Task A_tab_pressed_while_the_second_repository_is_read_again_opens_on_that_ones_start_page()
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        host.WritePage("backlog", "defaults/aardvark.md", "# Aardvark\n\nThe earliest page.\n");
        var window = host.Render("devbook", "?scope=docs");
        await PressTabAsync(window, "#tab-quality");
        AssertReports(window, host, "devbook", "scope=docs;tab=quality");
        var held = host.HoldMenuOf("backlog");
        await PressAsync(window, "backlog");

        host.AnnounceNewContent();
        await window.InvokeAsync(() => { });
        await PressTabAsync(window, "[id='tab-review/defaults']");
        held.SetResult();

        AssertReports(window, host, "devbook", "chapter=defaults/aardvark.md;scope=backlog");
        await ShowsPageAsync(window, "The earliest page.");
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Theory]
    [MemberData(nameof(TabsWithAnEditor))]
    public async Task Another_alias_of_the_same_clone_asked_for_during_an_edit_shows_what_was_typed(string tab, string edit, string file)
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        host.ShareClone("docs", "backlog");
        var window = await TypingAsync(host, tab, edit);

        await AskAsync(host, Query(("scope", "backlog")));

        await ShowsPageAsync(window, "Typed in docs.");
        Assert.Contains("Typed in docs.", host.ReadFile("docs", file), StringComparison.Ordinal);
        Assert.Equal("backlog", ShownRepository(window));
    }

    /// <summary>The page is asked for with its repository, so its editor is still on screen while
    /// the file is read.</summary>
    [Fact]
    public async Task A_document_edited_while_another_alias_of_its_clone_takes_over_shows_what_was_typed()
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        host.ShareClone("docs", "backlog");
        host.TurnEditingOn();
        var view = host.Context.Render<DesignDevbookView>(parameters => parameters
            .Add(design => design.RepositoryAlias, "docs")
            .Add(design => design.SelectedPath, "color-scheme.md"));
        await TypeAsync(view, "[data-testid='design-chapter-file-edit']");

        view.Render(parameters => parameters.Add(design => design.RepositoryAlias, "backlog"));

        await ShowsAsync(view, "Typed in docs.");
    }

    [Fact]
    public async Task A_document_edited_while_its_repository_is_left_and_returned_to_shows_what_was_typed()
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        host.TurnEditingOn();
        var view = host.Context.Render<DesignDevbookView>(parameters => parameters
            .Add(design => design.RepositoryAlias, "docs")
            .Add(design => design.SelectedPath, "color-scheme.md"));
        await TypeAsync(view, "[data-testid='design-chapter-file-edit']");

        view.Render(parameters => parameters.Add(design => design.RepositoryAlias, "backlog").Add(design => design.SelectedPath, null));
        view.Render(parameters => parameters.Add(design => design.RepositoryAlias, "docs").Add(design => design.SelectedPath, "color-scheme.md"));

        await ShowsAsync(view, "Typed in docs.");
    }

    [Fact]
    public async Task An_instruction_file_edited_while_its_repository_is_left_and_returned_to_shows_what_was_typed()
    {
        await using var host = new Host();
        host.WritePages("docs");
        host.WritePages("backlog");
        host.TurnEditingOn();
        const string file = ".github/instructions/first.instructions.md";
        var panel = host.Context.Render<InstructionsDevbookPanel>(parameters => parameters
            .Add(instructions => instructions.RepositoryAlias, "docs")
            .Add(instructions => instructions.SelectedPath, file));
        await TypeAsync(panel, "[data-testid='instructions-document-edit']");

        panel.Render(parameters => parameters.Add(instructions => instructions.RepositoryAlias, "backlog").Add(instructions => instructions.SelectedPath, null));
        panel.Render(parameters => parameters.Add(instructions => instructions.RepositoryAlias, "docs").Add(instructions => instructions.SelectedPath, file));

        await ShowsAsync(panel, "Typed in docs.");
    }

    /// <summary>The panel never leaves the chapter, so the window goes on naming it.</summary>
    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-window-remembers-what-it-last-showed</remarks>
    [Fact]
    public async Task The_first_repository_pressed_again_reports_the_architecture_chapter_on_screen()
    {
        await using var host = new Host();
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);
        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=docs");

        await window.InvokeAsync(async () =>
        {
            await Task.WhenAll(PressChipAsync(window, "backlog"), PressChipAsync(window, "docs"));
        });

        await ArchitectureIsReadAsync(window, "docs");
        await ShowsPageAsync(window, "The blocks of docs.");
        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=docs");
    }

    [Theory]
    [MemberData(nameof(TabsWithPages))]
    public async Task A_relabelled_repository_keeps_its_open_page(string tab, string page, string start)
    {
        await using var host = new Host();
        host.WritePages("docs");
        var window = await OnSecondPageAsync(host, tab, page);
        var open = host.Windows.LastShowing!.Value.Query.Split(';')[0];
        Assert.NotEqual($"chapter={start}", open);

        Assert.IsType<Ok>(host.Settings.SetRepositories(host.Settings.Current.Repositories
            .Select(repository => repository.Alias == "docs" ? repository with { Alias = "handbook" } : repository)).Value);

        window.WaitForAssertion(() => Assert.Equal("handbook", ShownRepository(window)), Patience);
        window.WaitForAssertion(() => Assert.StartsWith($"{open};", host.Windows.LastShowing?.Query, StringComparison.Ordinal), Patience);
        await ShowsPageAsync(window, "The second page of docs.");
    }

    /// <summary>A tab, its row for the second page <see cref="Host.WritePages"/> writes, and the
    /// page it starts on.</summary>
    public static TheoryData<string, string, string> TabsWithPages => new()
    {
        { "design", "Interaction Guidelines", ".design/color-scheme.md" },
        { "ai", "01 Specify", ".ai/adoption-map.md" },
        { "domain", "Behaviour", ".domain/tasks/domain.md" },
        { "instructions", "Second", "instructions/.github/instructions/first.instructions.md" },
        { "review/defaults", "Inner", "defaults/alpha.md" },
    };

    /// <summary>A tab, the Edit of its start page, and that page's file.</summary>
    public static TheoryData<string, string, string> TabsWithAnEditor => new()
    {
        { "design", "[data-testid='design-chapter-file-edit']", ".devbook/design/color-scheme.md" },
        { "ai", "[data-testid='ai-chapter-file-edit']", ".devbook/ai/adoption-map.md" },
        { "domain", "[data-testid='domain-chapter-file-edit']", ".devbook/domain/tasks/domain.md" },
        { "instructions", "[data-testid='instructions-document-edit']", ".github/instructions/first.instructions.md" },
    };

    private const string Editor = "[data-testid='devbook-chapter-surface'] textarea";

    /// <summary>A window on the start page of a tab of docs, with text typed and not saved.</summary>
    private static async Task<IRenderedComponent<SurfaceWindow>> TypingAsync(Host host, string tab, string edit)
    {
        host.TurnEditingOn();
        var window = host.Render("devbook", "?scope=docs");
        await PressTabAsync(window, $"#tab-{tab}");
        if (tab == "domain") await PressTabAsync(window, "[data-testid='domain-view-mode-written']");
        await ShowsPageAsync(window, "The first page of docs.");
        await TypeAsync(window, edit);
        return window;
    }

    private static async Task TypeAsync<TComponent>(IRenderedComponent<TComponent> component, string edit)
        where TComponent : IComponent
    {
        component.WaitForElement(edit, Patience);
        await component.InvokeAsync(() => component.Find(edit).ClickAsync(new MouseEventArgs()));
        component.WaitForElement(Editor, Patience);
        await component.InvokeAsync(() => component.Find(Editor).InputAsync(new ChangeEventArgs { Value = "# First page\n\n## Opening\n\nTyped in docs.\n" }));
    }

    /// <summary>Waits until the file is read, with no editor on screen, and reads
    /// <paramref name="text"/>.</summary>
    private static Task ShowsAsync<TComponent>(IRenderedComponent<TComponent> component, string text)
        where TComponent : IComponent
    {
        var shown = string.Empty;
        return Polling.WaitUntilAsync(
            () => component.InvokeAsync(() =>
            {
                shown = string.Join(' ', component.FindAll(".file-view__body").Select(body => body.TextContent));
                return component.FindAll(Editor).Count == 0 && shown.Contains(text, StringComparison.Ordinal);
            }),
            () => $"The file does not show \"{text}\". It shows: {shown}");
    }

    private static async Task<IRenderedComponent<SurfaceWindow>> OnSecondPageAsync(Host host, string tab, string page)
    {
        var window = host.Render("devbook", "?scope=docs");
        await PressTabAsync(window, $"[id='tab-{tab}']");
        await PressAsync(window, ".devbook-menu__item", page);
        await ShowsPageAsync(window, "The second page of docs.");
        return window;
    }

    /// <summary>Waits until the open tab reads <paramref name="text"/> and no other of the pages
    /// <see cref="Host.WritePages"/> writes. Checked in one turn of the renderer, as
    /// <see cref="ArchitectureIsReadAsync"/> is.</summary>
    private static async Task ShowsPageAsync(IRenderedComponent<SurfaceWindow> window, string text, string? without = null)
    {
        var shown = string.Empty;
        await Polling.WaitUntilAsync(
            () => window.InvokeAsync(() =>
            {
                shown = string.Join(' ', window.FindAll(".devbook-stack__section:not([hidden])").Select(section => section.TextContent));
                return shown.Contains(text, StringComparison.Ordinal)
                    && (without is null || !shown.Contains(without, StringComparison.Ordinal))
                    && Pages.All(page => page == text || !shown.Contains(page, StringComparison.Ordinal));
            }),
            () => $"The tab does not show \"{text}\" alone. It shows: {string.Join(' ', shown.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}");
    }

    private static readonly string[] Pages =
        [.. from order in new[] { "first", "second" } from alias in new[] { "docs", "backlog" } select $"The {order} page of {alias}."];

    [Fact]
    public async Task The_pressed_repository_pressed_again()
    {
        await using var host = new Host();
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=docs");
        var before = host.Windows.LastShowing;

        await PressAsync(window, "docs");

        Assert.Equal(["docs"], Pressed(window));
        Assert.Equal("docs", ShownRepository(window));
        Assert.Equal(before, host.Windows.LastShowing);
    }

    [Fact]
    public async Task An_archived_repository_named_by_a_link()
    {
        await using var host = new Host();
        Archive(host, "backlog");

        var window = host.Render("devbook", "?scope=backlog");

        Assert.Equal("backlog", ShownRepository(window));
        Assert.Empty(Pressed(window));
        Assert.Null(Unknown(window));
    }

    [Fact]
    public async Task A_mistyped_repository_in_a_link()
    {
        await using var host = new Host();

        var window = host.Render("devbook", "?scope=JSdotNet/Dosc");

        Assert.Equal("No repository called JSdotNet/Dosc is configured.", Unknown(window));
        Assert.Equal(["web", "backlog", "docs"], Chips(window));
        Assert.Empty(Pressed(window));
        Assert.Empty(window.FindComponents<DevbookPane>());

        await PressAsync(window, "docs");

        Assert.Equal("docs", ShownRepository(window));
        Assert.Null(Unknown(window));
    }

    [Fact]
    public async Task The_repository_is_added_while_the_window_is_open()
    {
        await using var host = new Host();
        var window = host.Render("devbook", "?scope=JSdotNet/Api");
        Assert.Equal("No repository called JSdotNet/Api is configured.", Unknown(window));

        Assert.IsType<Ok>(host.Settings.AddRepository(Assert.Single(GitHubSettings.ParseText("api = JSdotNet/Api").Item1)).Value);

        window.WaitForAssertion(() => Assert.Equal(["api"], Pressed(window)), Patience);
        Assert.Equal("api", ShownRepository(window));
        Assert.Null(Unknown(window));
    }

    /// <summary>The scope is read by the surface the window turns to next.</summary>
    [Fact]
    public async Task A_repository_added_while_the_window_is_open_is_the_windows_scope_too()
    {
        await using var host = new Host();
        var window = host.Render("devbook", "?scope=JSdotNet/Api");
        Assert.IsType<Ok>(host.Settings.AddRepository(Assert.Single(GitHubSettings.ParseText("api = JSdotNet/Api").Item1)).Value);
        window.WaitForAssertion(() => Assert.Equal(["api"], Pressed(window)), Patience);

        await window.InvokeAsync(() => host.Navigator.Show("rows"));

        window.WaitForAssertion(() => Assert.Equal(("rows", "scope=api"), host.Windows.LastShowing), Patience);
    }

    [Fact]
    public async Task A_repository_on_screen_gives_way_to_an_unreadable_registry_and_comes_back_with_it()
    {
        await using var host = new Host();
        var window = host.Render("devbook", "?scope=docs");
        Assert.Equal("docs", ShownRepository(window));
        var registry = await File.ReadAllTextAsync(host.Settings.RegistryPath, TestContext.Current.CancellationToken);

        await ReplaceRegistryAsync("{ not json");
        window.WaitForAssertion(() => Assert.Equal("The repository list could not be read.", Unknown(window)), Patience);
        Assert.Empty(window.FindComponents<DevbookPane>());

        await ReplaceRegistryAsync(registry);
        window.WaitForAssertion(() => Assert.Equal("docs", ShownRepository(window)), Patience);
        Assert.Equal(["docs"], Pressed(window));
        Assert.Null(Unknown(window));
        Assert.DoesNotContain("Turn on Devbook in Settings", window.Markup, StringComparison.Ordinal);

        async Task ReplaceRegistryAsync(string content)
        {
            await File.WriteAllTextAsync(host.Settings.RegistryPath, content, TestContext.Current.CancellationToken);
            host.Settings.Reload();
        }
    }

    [Fact]
    public async Task The_repository_on_screen_removed_is_said_as_not_configured()
    {
        await using var host = new Host();
        var window = host.Render("devbook", "?scope=docs");

        Assert.IsType<Ok>(host.Settings.RemoveRepository("docs").Value);

        window.WaitForAssertion(() => Assert.Equal("No repository called docs is configured.", Unknown(window)), Patience);
        Assert.Empty(window.FindComponents<DevbookPane>());
    }

    [Fact]
    public async Task A_repository_named_while_the_registry_cannot_be_read_is_not_said_as_not_configured()
    {
        await using var host = new Host(unreadableRegistry: true);

        var window = host.Render("devbook", "?scope=docs");

        Assert.Equal("The repository list could not be read.", Unknown(window));
    }

    [Fact]
    public async Task An_empty_scope_asks_as_none_does()
    {
        await using var host = new Host();

        var window = host.Render("devbook", "?scope=");

        Assert.NotNull(Ask(window));
        Assert.Empty(window.FindComponents<DevbookPane>());
    }

    [Fact]
    public async Task Another_repository_asked_of_the_window_presses_its_chip()
    {
        await using var host = new Host();
        var window = host.Render("devbook", "?scope=docs");

        await window.InvokeAsync(() => AskAsync(host, Query(("scope", "backlog"))));

        window.WaitForAssertion(() => Assert.Equal(["backlog"], Pressed(window)), Patience);
        Assert.Equal("backlog", ShownRepository(window));
    }

    [Fact]
    public async Task A_chapter_of_any_repository_followed_in_the_window_opens_one_more_and_leaves_this_one()
    {
        await using var host = new Host();
        var window = host.Render("devbook", "?scope=docs");
        window.WaitForAssertion(() => Assert.Equal("docs", ShownRepository(window)), Patience);

        await window.InvokeAsync(() => host.Navigator.Show("devbook", Query(("scope", "backlog"), ("chapter", BuildingBlocks))));
        await window.InvokeAsync(() => host.Navigator.Show("devbook", Query(("scope", "docs"), ("chapter", BuildingBlocks))));

        window.WaitForAssertion(() => Assert.Equal(["backlog", "docs"], host.Windows.Opened.Select(opened => opened.Query["scope"])), Patience);
        Assert.Equal("docs", ShownRepository(window));
    }

    /// <summary>local ADR 0098 §7</summary>
    [Theory]
    [InlineData("?scope=docs&chapter=.devbook%2Fdomain%2Ftasks%2Fdomain.md")]
    [InlineData("?scope=docs")]
    public async Task A_chapter_read_after_the_one_the_window_opened_on(string query)
    {
        await using var host = new Host();
        var window = host.Render("devbook", query);
        await PressTabAsync(window, "#tab-arc42");
        var asked = window.FindComponent<DevbookSurface>().Instance.Query;

        await PressAsync(window, "[data-testid='arc42-surface-chapter']", "Building block view");

        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);
        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=docs");
        Assert.Same(asked, window.FindComponent<DevbookSurface>().Instance.Query);
    }

    /// <summary>What a window reports is what opens it again, so each page is opened by its
    /// report.</summary>
    [Theory]
    [InlineData(".devbook/domain/tasks/features.md#capture", ".domain/tasks/features.md#capture", "#tab-domain")]
    [InlineData(".domain/tasks/", ".domain/tasks/", "#tab-domain")]
    [InlineData(".tech/", ".tech/", "#tab-tech")]
    [InlineData(".devbook/tech/shared.md#net", ".tech/shared.md#net", "#tab-tech")]
    [InlineData(".arc42/", ".arc42/", "#tab-arc42")]
    public async Task A_page_is_reported_by_what_opens_it_again(string chapter, string reported, string tab)
    {
        await using var host = new Host();
        host.WriteTechnology("docs");

        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(chapter)}");

        window.WaitForAssertion(() => Assert.Equal("true", window.Find(tab).GetAttribute("aria-selected")), Patience);
        AssertReports(window, host, "devbook", $"chapter={reported};scope=docs");
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-window-remembers-what-it-last-showed</remarks>
    [Fact]
    public async Task A_technology_chapter_left_for_the_views_is_reported_by_its_folder()
    {
        await using var host = new Host();
        host.WriteTechnology("docs");
        var window = await OnTechnologyChapterAsync(host);

        await PressTabAsync(window, "[data-testid='technology-chapter-back']");

        AssertReports(window, host, "devbook", "chapter=.tech/;scope=docs");
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-devbook-window-shows-one-repository</remarks>
    [Fact]
    public async Task Another_repository_pressed_closes_the_technology_chapter()
    {
        await using var host = new Host();
        host.WriteTechnology("docs");
        host.WriteTechnology("backlog");
        var window = await OnTechnologyChapterAsync(host);

        await PressAsync(window, "backlog");

        AssertReports(window, host, "devbook", "chapter=.tech/;scope=backlog");
        window.WaitForAssertion(() => Assert.NotEmpty(window.FindAll("[data-testid='technology-tabs']:not([hidden])")), Patience);
        Assert.Empty(window.FindAll("[data-testid='tech-devbook-view']"));
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-refresh-reads-the-source-again</remarks>
    [Fact]
    public async Task A_technology_chapter_whose_file_is_gone_gives_way_to_the_views()
    {
        await using var host = new Host();
        host.WriteTechnology("docs");
        var window = await OnTechnologyChapterAsync(host);

        host.TakeFolderAway("docs", ".devbook/tech/shared.md");

        AssertReports(window, host, "devbook", "chapter=.tech/;scope=docs");
        window.WaitForAssertion(() => Assert.Empty(window.FindAll("[data-testid='tech-devbook-view']")), Patience);
    }

    [Fact]
    public async Task A_technology_folder_that_goes_away_and_comes_back_shows_the_chapter_again()
    {
        await using var host = new Host();
        host.WriteTechnology("docs");
        var window = await OnTechnologyChapterAsync(host);

        host.TakeCloneAway("docs");
        window.WaitForAssertion(() => Assert.Empty(window.FindAll("[data-testid='tech-chapter-file']")), Patience);
        host.BringCloneBack("docs");

        window.WaitForAssertion(() => Assert.Contains("The runtime of docs.", TechnologyChapter(window), StringComparison.Ordinal), Patience);
        AssertReports(window, host, "devbook", "chapter=.tech/shared.md#net;scope=docs");
    }

    /// <summary>The editor writes its last text as it closes, and the views read the file after that.</summary>
    [Fact]
    public async Task A_technology_renamed_in_its_chapter_is_renamed_in_the_views_on_the_way_back()
    {
        await using var host = new Host();
        host.WriteTechnology("docs");
        host.TurnEditingOn();
        var window = await OnTechnologyChapterAsync(host);
        await PressTabAsync(window, "[data-testid='tech-chapter-file-edit']");
        window.WaitForElement(Editor, Patience);
        await window.InvokeAsync(() => window.Find(Editor).InputAsync(new ChangeEventArgs { Value = Host.TechnologyLayer("Mono", "docs") }));

        await PressTabAsync(window, "[data-testid='technology-chapter-back']");

        window.WaitForAssertion(() => Assert.Contains("Mono", window.Find("[data-testid='technology-inspector']").TextContent, StringComparison.Ordinal), Patience);
    }

    private static async Task<IRenderedComponent<SurfaceWindow>> OnTechnologyChapterAsync(Host host)
    {
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(".tech/shared.md#net")}");
        window.WaitForAssertion(() => Assert.Contains("The runtime of docs.", TechnologyChapter(window), StringComparison.Ordinal), Patience);
        AssertReports(window, host, "devbook", "chapter=.tech/shared.md#net;scope=docs");
        await window.InvokeAsync(() => { });
        return window;
    }

    private static string TechnologyChapter(IRenderedComponent<SurfaceWindow> window) =>
        window.Find("[data-testid='tech-chapter-file'] .file-view__body").TextContent;

    [Fact]
    public async Task A_C4_view_opened_after_a_chapter()
    {
        await using var host = new Host();
        host.WriteModel("docs");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);

        await PressAsync(window, "[data-testid='arc42-surface-view']", "Containers");

        AssertReports(window, host, "devbook", "chapter=.arc42/workspace.dsl#containers;scope=docs");
    }

    /// <summary>A view of a model drawn from the chapters is named by its chapter, so the folder is
    /// what opens the picture again.</summary>
    [Fact]
    public async Task A_view_drawn_from_the_chapters_opened_after_a_chapter()
    {
        await using var host = new Host();
        host.WriteDerivedModel("docs");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(ReportedIntroduction)}");
        window.WaitForAssertion(() => Assert.Contains("Introduction", ChapterText(window), StringComparison.Ordinal), Patience);

        await PressAsync(window, "[data-testid='arc42-surface-view']", "Containers");

        AssertReports(window, host, "devbook", "chapter=.arc42/;scope=docs");
        Assert.Empty(window.FindAll("[data-testid='arc42-document']"));
        Assert.Contains("Orders", window.Find("[data-testid='arc42-surface-explorer']").TextContent, StringComparison.Ordinal);

        var again = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(".arc42/")}");
        again.WaitForElement("[data-testid='arc42-c4-derived']", Patience);
        Assert.Empty(again.FindAll("[data-testid='arc42-document']"));
    }

    [Fact]
    public async Task A_chapter_gone_since_opens_the_Devbook_as_with_none()
    {
        await using var host = new Host();

        var window = host.Render("devbook", "?scope=docs&chapter=.arc42%2F99-gone.md");

        AssertReports(window, host, "devbook", "chapter=instructions/;scope=docs");
    }

    [Fact]
    public async Task The_Quality_tab_is_remembered()
    {
        await using var host = new Host();
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=docs");

        await PressTabAsync(window, "#tab-quality");
        AssertReports(window, host, "devbook", "scope=docs;tab=quality");

        var again = host.Render("devbook", "?scope=docs&tab=quality");
        again.WaitForAssertion(() => Assert.Equal("true", again.Find("#tab-quality").GetAttribute("aria-selected")), Patience);
    }

    /// <summary>local ADR 0098 §7. The note asked for again shows again: the reader's own reading
    /// is never handed to the surface as a request.</summary>
    [Fact]
    public async Task A_Brain_note_read_after_the_one_the_window_opened_on()
    {
        await using var host = new Host();
        host.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        host.WriteNote("work/plan.md", "# Plan\n\nThe plan.\n");
        host.WriteNote("work/health.md", "# Health\n\nThe health.\n");
        var window = host.Render("brain", "?chapter=work/plan.md");
        window.WaitForAssertion(() => Assert.Contains("The plan.", NoteText(window), StringComparison.Ordinal), Patience);
        var asked = window.FindComponent<BrainSurface>().Instance.Query;

        await PressAsync(window, ".devbook-menu__item", "Health");

        window.WaitForAssertion(() => Assert.Contains("The health.", NoteText(window), StringComparison.Ordinal), Patience);
        AssertReports(window, host, "brain", "chapter=work/health.md");
        Assert.Same(asked, window.FindComponent<BrainSurface>().Instance.Query);

        await host.Windows.Attached[WindowKey](new SurfaceRequest("brain", Query()));
        Assert.Contains("The health.", NoteText(window), StringComparison.Ordinal);
        AssertReports(window, host, "brain", "chapter=work/health.md");

        await host.Windows.Attached[WindowKey](new SurfaceRequest("brain", Query(("chapter", "work/plan.md"))));
        window.WaitForAssertion(() => Assert.Contains("The plan.", NoteText(window), StringComparison.Ordinal), Patience);
        AssertReports(window, host, "brain", "chapter=work/plan.md");
    }

    [Fact]
    public async Task A_Brain_note_asked_for_that_is_gone_keeps_the_note_the_reader_is_on()
    {
        await using var host = new Host();
        host.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        host.WriteNote("work/plan.md", "# Plan\n\nThe plan.\n");
        var window = host.Render("brain", "?chapter=work/plan.md");
        window.WaitForAssertion(() => Assert.Contains("The plan.", NoteText(window), StringComparison.Ordinal), Patience);

        await host.Windows.Attached[WindowKey](new SurfaceRequest("brain", Query(("chapter", "work/gone.md"))));

        Assert.Contains("The plan.", NoteText(window), StringComparison.Ordinal);
        AssertReports(window, host, "brain", "chapter=work/plan.md");
    }

    /// <summary>A Brain on a drive that is not there yet at the start.</summary>
    [Fact]
    public async Task A_Brain_that_cannot_be_read_leaves_the_remembered_note()
    {
        await using var host = new Host(brainSet: false);

        var window = host.Render("brain", "?chapter=work/plan.md");

        window.WaitForElement("[data-testid='devbook-brain-first-use']", Patience);
        AssertReports(window, host, "brain", "chapter=work/plan.md");
    }

    /// <summary>A clone on a drive that is not there yet at the start: the chapter stays
    /// remembered, and opens once its folder can be read.</summary>
    [Theory]
    [InlineData(ReportedBuildingBlocks)]
    [InlineData(".arc42/workspace.dsl#containers")]
    public async Task A_repository_that_cannot_be_read_leaves_the_remembered_chapter(string chapter)
    {
        await using var host = new Host();
        host.TakeCloneAway("docs");

        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(chapter)}");

        await UnreadableAsync(window);
        await UnreadableTabAsync(window, "#tab-domain");
        AssertReports(window, host, "devbook", $"chapter={chapter};scope=docs");
    }

    [Theory]
    [InlineData(ReportedBuildingBlocks, "[data-testid='arc42-chapter-file']")]
    [InlineData(".arc42/workspace.dsl#containers", "[data-testid='arc42-surface-explorer']")]
    public async Task A_remembered_chapter_opens_once_its_repository_can_be_read(string chapter, string shown)
    {
        await using var host = new Host();
        host.WriteModel("docs");
        host.TakeCloneAway("docs");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(chapter)}");
        await UnreadableAsync(window);

        host.BringCloneBack("docs");

        window.WaitForElement(shown, Patience);
        AssertReports(window, host, "devbook", $"chapter={chapter};scope=docs");
    }

    /// <summary>Only the remembered page's folder is missing. The pane reports nothing while it
    /// waits, so a report says the wait is over.</summary>
    [Theory]
    [InlineData(false, ".arc42/workspace.dsl#containers")]
    [InlineData(true, ".arc42/")]
    public async Task A_C4_view_opened_while_a_chapter_waits_ends_the_wait(bool derived, string reported)
    {
        await using var host = new Host();
        if (derived) host.WriteDerivedModel("docs");
        else host.WriteModel("docs");
        host.ShowFolders("docs", ".arc42");
        host.AddReviewFolders("docs", "defaults");
        host.TakeFolderAway("docs", "defaults");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString("defaults/alpha.md")}");
        window.WaitForElement("[data-testid='arc42-surface-explorer']", Patience);

        await PressAsync(window, "[data-testid='arc42-surface-view']", "Containers");
        AssertReports(window, host, "devbook", $"chapter={reported};scope=docs");
    }

    /// <summary>The Architecture panel can draw before the menu has landed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_C4_view_opened_while_the_menu_loads_ends_the_wait_of_a_chapter(bool available)
    {
        await using var host = new Host();
        host.WriteModel("docs");
        host.ShowFolders("docs", ".arc42");
        host.AddReviewFolders("docs", "defaults");
        if (!available) host.TakeFolderAway("docs", "defaults");
        var menu = host.HoldMenuAt("defaults");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString("defaults/alpha.md")}");
        window.WaitForElement("[data-testid='arc42-surface-explorer']", Patience);

        await PressAsync(window, "[data-testid='arc42-surface-view']", "Containers");
        menu.SetResult();

        AssertReports(window, host, "devbook", "chapter=.arc42/workspace.dsl#containers;scope=docs");
        Assert.Equal("containers", window.FindComponent<C4ZoomExplorer>().Instance.ViewKey);
    }

    /// <summary>The view the panel of the next repository opens on is no pick of the reader's.</summary>
    [Fact]
    public async Task A_chapter_asked_for_in_another_repository_opens_when_its_architecture_draws_before_its_menu()
    {
        await using var host = new Host();
        foreach (var alias in new[] { "docs", "backlog" })
        {
            host.WriteModel(alias);
            host.ShowFolders(alias, ".arc42");
        }

        host.AddReviewFolders("backlog", "defaults");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(".arc42/workspace.dsl#landscape")}");
        window.WaitForElement("[data-testid='arc42-surface-explorer']", Patience);

        // In the picture: a view picked from the list is asked for again in the next repository.
        var explorer = window.FindComponent<C4ZoomExplorer>();
        await explorer.InvokeAsync(() => explorer.Instance.ZoomIn(C4MermaidWriter.AliasOf("app"), "landscape"));
        AssertReports(window, host, "devbook", "chapter=.arc42/workspace.dsl#containers;scope=docs");

        var menu = host.HoldMenuAt("defaults");
        await window.InvokeAsync(() => AskAsync(host, Query(("scope", "backlog"), ("chapter", "defaults/alpha.md"))));
        await Polling.WaitUntilAsync(() => window.InvokeAsync(() =>
            window.FindComponents<Arc42DevbookPanel>().SingleOrDefault()?.Instance.RepositoryAlias == "backlog"
            && window.FindAll("[data-testid='arc42-loading']").Count == 0
            && window.FindAll("[data-testid='arc42-surface-explorer']").Count == 1));
        menu.SetResult();

        // The text first: a window says what it was asked for before the pane has shown it.
        window.WaitForAssertion(() => Assert.Contains("The alpha guide.", window.Markup, StringComparison.Ordinal), Patience);
        AssertReports(window, host, "devbook", "chapter=defaults/alpha.md;scope=backlog");
    }

    /// <summary>Search takes the Architecture panel off screen; the view it opens on once back is
    /// no pick of the reader's.</summary>
    [Fact]
    public async Task A_search_result_pressed_while_the_menu_reloads_opens_after_a_view_was_picked()
    {
        await using var host = new Host();
        host.Context.Services.AddSingleton<IDevbookSearch>(new CaptureSearch());
        host.WriteModel("docs");
        host.ShowFolders("docs", ".arc42", ".domain");
        host.AddReviewFolders("docs", "defaults");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(".arc42/workspace.dsl#landscape")}");
        window.WaitForElement("[data-testid='arc42-surface-explorer']", Patience);
        var explorer = window.FindComponent<C4ZoomExplorer>();
        await explorer.InvokeAsync(() => explorer.Instance.ZoomIn(C4MermaidWriter.AliasOf("app"), "landscape"));
        AssertReports(window, host, "devbook", "chapter=.arc42/workspace.dsl#containers;scope=docs");

        await PressAsync(window, "[data-testid='devbook-search-toggle']", "Search");
        window.WaitForElement("[data-testid='devbook-search-input'] input", Patience);
        await window.InvokeAsync(() => window.Find("[data-testid='devbook-search-input'] input").InputAsync(new ChangeEventArgs { Value = "capture" }));
        window.WaitForElement(".devbook-search__open", Patience);
        var menu = await host.ReloadMenuHeldAtAsync("defaults");
        await PressAsync(window, ".devbook-search__open", "Capture");
        window.WaitForElement("[data-testid='arc42-surface-explorer']", Patience);
        await window.InvokeAsync(() => { });
        menu.SetResult();

        AssertReports(window, host, "devbook", "chapter=.domain/tasks/features.md#capture;scope=docs");
    }

    [Fact]
    public async Task A_C4_view_opened_from_a_document_while_the_menu_loads_ends_the_wait_of_a_chapter()
    {
        await using var host = new Host();
        host.WriteModel("docs");
        host.ShowFolders("docs", ".arc42");
        host.AddReviewFolders("docs", "defaults");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        await ArchitectureIsReadAsync(window, "docs");
        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=docs");

        var menu = await host.ReloadMenuHeldAtAsync("defaults");
        await window.InvokeAsync(() => AskAsync(host, Query(("scope", "docs"), ("chapter", "defaults/alpha.md"))));
        await PressAsync(window, "[data-testid='arc42-surface-view']", "Containers");
        menu.SetResult();

        AssertReports(window, host, "devbook", "chapter=.arc42/workspace.dsl#containers;scope=docs");
        Assert.Equal("containers", window.FindComponent<C4ZoomExplorer>().Instance.ViewKey);
    }

    /// <summary>What the panel falls back on is no pick of the reader's.</summary>
    [Fact]
    public async Task A_folder_that_goes_away_and_comes_back_shows_the_readers_chapter_again()
    {
        await using var host = new Host();
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=docs");
        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);

        host.TakeCloneAway("docs");
        await UnreadableAsync(window);
        host.BringCloneBack("docs");

        await ArchitectureIsReadAsync(window, "docs");
        Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal);
        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=docs");
    }

    /// <summary>Both repositories open on a page of one path, so the switch leaves the path asked
    /// for as it was.</summary>
    [Fact]
    public async Task A_file_that_goes_away_and_comes_back_after_a_switch_shows_its_page_again()
    {
        const string file = ".devbook/architecture/01-introduction-and-goals.md";
        await using var host = new Host();
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(ReportedIntroduction)}");
        AssertReports(window, host, "devbook", $"chapter={ReportedIntroduction};scope=docs");
        await ArchitectureIsReadAsync(window, "docs");
        await PressAsync(window, "backlog");
        await ArchitectureIsReadAsync(window, "backlog");
        AssertReports(window, host, "devbook", $"chapter={ReportedIntroduction};scope=backlog");

        host.TakeFolderAway("backlog", file);
        window.WaitForAssertion(() => Assert.Contains("The blocks of backlog.", ChapterText(window), StringComparison.Ordinal), Patience);
        host.BringFolderBack("backlog", file);

        window.WaitForAssertion(() => Assert.Contains("Introduction", ChapterText(window), StringComparison.Ordinal), Patience);
        AssertReports(window, host, "devbook", $"chapter={ReportedIntroduction};scope=backlog");
    }

    [Fact]
    public async Task A_repository_that_goes_away_while_it_is_read_leaves_the_remembered_chapter()
    {
        await using var host = new Host();
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=docs");

        host.TakeCloneAway("docs");
        await UnreadableTabAsync(window, "#tab-domain");

        AssertReports(window, host, "devbook", $"chapter={ReportedBuildingBlocks};scope=docs");
    }

    [Fact]
    public async Task A_page_of_a_review_folder_is_remembered()
    {
        await using var host = new Host();
        host.AddReviewFolders("docs", "defaults", "defaults/guides");
        var window = host.Render("devbook", "?scope=docs");
        await PressTabAsync(window, "[id='tab-review/defaults/guides']");
        AssertReports(window, host, "devbook", "chapter=defaults/guides/alpha.md;scope=docs");

        await PressAsync(window, ".devbook-menu__item", "Inner");
        AssertReports(window, host, "devbook", "chapter=defaults/guides/inner.md;scope=docs");

        var again = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString("defaults/guides/inner.md")}");
        again.WaitForAssertion(() => Assert.Contains("The inner page.", again.Markup, StringComparison.Ordinal), Patience);
    }

    /// <summary>The address names the page, not the tab: it opens again under the inner folder.</summary>
    [Fact]
    public async Task A_page_two_review_folders_hold_is_reported()
    {
        await using var host = new Host();
        host.AddReviewFolders("docs", "defaults", "defaults/guides");
        var window = host.Render("devbook", "?scope=docs");
        await PressTabAsync(window, "[id='tab-review/defaults']");
        await PressAsync(window, ".devbook-menu__item", "Guides");

        await PressAsync(window, ".devbook-menu__item", "Inner");

        AssertReports(window, host, "devbook", "chapter=defaults/guides/inner.md;scope=docs");
    }

    [Fact]
    public async Task A_C4_view_both_repositories_have_is_reported_of_the_one_picked()
    {
        await using var host = new Host();
        host.WriteModel("docs");
        host.WriteModel("backlog");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(".arc42/workspace.dsl#landscape")}");
        AssertReports(window, host, "devbook", "chapter=.arc42/workspace.dsl#landscape;scope=docs");

        await PressAsync(window, "backlog");

        AssertReports(window, host, "devbook", "chapter=.arc42/workspace.dsl#landscape;scope=backlog");
    }

    /// <summary>The chapter that waits for its folder is one repository's.</summary>
    [Fact]
    public async Task A_remembered_chapter_that_waits_is_dropped_with_its_repository()
    {
        await using var host = new Host();
        host.TakeCloneAway("docs");
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        await UnreadableAsync(window);

        await PressAsync(window, "backlog");

        AssertReports(window, host, "devbook", "chapter=instructions/;scope=backlog");
    }

    [Fact]
    public async Task A_hidden_Brain_file_is_not_remembered()
    {
        await using var host = new Host();
        host.AddBrainSetup();
        host.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        host.WriteNote("work/plan.md", "# Plan\n\nThe plan.\n");
        host.WriteNote("_templates/recipe.md", "# Recipe\n");
        var window = host.Render("brain", "?chapter=work/plan.md");
        AssertReports(window, host, "brain", "chapter=work/plan.md");

        await PressTabAsync(window, "[data-testid='brain-setup-button']");
        await PressTabAsync(window, "[data-testid='brain-setup-template-recipe.md']");

        AssertReports(window, host, "brain", "");
    }

    [Fact]
    public async Task All_documents_of_a_folder_is_remembered()
    {
        await using var host = new Host();
        host.WriteDesign("docs");
        var window = host.Render("devbook", "?scope=docs");
        await PressTabAsync(window, "#tab-design");
        AssertReports(window, host, "devbook", "chapter=.design/color-scheme.md;scope=docs");

        await PressAsync(window, ".devbook-menu__item", "All documents");
        window.WaitForAssertion(() => Assert.DoesNotContain("color-scheme", host.Windows.LastShowing?.Query, StringComparison.Ordinal), Patience);
        var remembered = Assert.Single(host.Windows.LastShowing!.Value.Query.Split(';'), part => part.StartsWith("chapter=", StringComparison.Ordinal))["chapter=".Length..];

        var again = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(remembered)}");
        again.WaitForAssertion(() =>
        {
            Assert.Contains("The colours.", again.Markup, StringComparison.Ordinal);
            Assert.Contains("The interactions.", again.Markup, StringComparison.Ordinal);
        }, Patience);
    }

    /// <summary>A chapter, a task and the Atlas, each pressed in the Brain window: every one
    /// goes to its own window, and the Brain stays on its note.</summary>
    [Fact]
    public async Task The_Brain_window_keeps_its_note_when_a_link_is_followed_out_of_it()
    {
        await using var host = new Host();
        host.WriteNote("work/plan.md", $"# Plan\n\nSee [the blocks](repo:backlog/{BuildingBlocks}).\n");
        var window = host.Render("brain", "?chapter=work/plan.md");
        window.WaitForElement("[data-testid='brain-repo-link'] button", Patience);

        await window.ClickAsync("[data-testid='brain-repo-link'] button");
        window.WaitForAssertion(() => Assert.Equal("devbook", Assert.Single(host.Windows.Opened).SurfaceId), Patience);
        Assert.Equal(("backlog", BuildingBlocks), (host.Windows.Opened[0].Query["scope"], host.Windows.Opened[0].Query["chapter"]));

        var task = Guid.NewGuid().ToString();
        await window.InvokeAsync(() => window.FindComponent<DevbookPane>().Instance.OnOpenTask.InvokeAsync(task));
        window.WaitForAssertion(() => Assert.Equal(1, host.Windows.Activations), Patience);
        var shown = Assert.Single(host.MainWindowRequests);
        Assert.Equal(("tasks", task), (shown.SurfaceId, shown.Value("entry")));

        host.TurnLobesAtlas(on: true);
        await window.ClickAsync(AtlasButton);
        window.WaitForAssertion(() => Assert.Equal(["atlas"], host.Windows.FocusedAny), Patience);

        Assert.NotEmpty(window.FindAll("[data-testid='brain-surface'] [data-testid='brain-repo-link']"));
        Assert.Equal(("brain", "chapter=work/plan.md"), host.Windows.LastShowing);
    }

    private const string AtlasButton = "[data-testid='devbook-atlas-toggle']";

    /// <summary>Pressed twice: the second press asks for the open window, and the Brain stays on
    /// its note both times.</summary>
    [Fact]
    public async Task Flag_off()
    {
        await using var host = new Host();
        host.WriteNote("work/plan.md", "# Plan\n\nThe plan.\n");
        var brain = host.Render("brain", "?chapter=work/plan.md");
        brain.WaitForElement(AtlasButton, Patience);

        await brain.ClickAsync(AtlasButton);
        await brain.ClickAsync(AtlasButton);

        brain.WaitForAssertion(() => Assert.Equal(["atlas", "atlas"], host.Windows.FocusedAny), Patience);
        Assert.Empty(brain.FindAll("[data-testid='devbook-atlas']"));
        brain.WaitForAssertion(() => Assert.Contains("The plan.", brain.Find("[data-testid='brain-note']").TextContent, StringComparison.Ordinal), Patience);
        brain.WaitForAssertion(() => Assert.Equal(("brain", "chapter=work/plan.md"), host.Windows.LastShowing), Patience);

        var (surface, query) = host.Windows.Opened[0];
        var atlas = host.Render(surface, "?" + string.Join('&', query.Select(pair => $"{pair.Key}={pair.Value}")));

        atlas.WaitForAssertion(() => Assert.Equal("Brain atlas", atlas.Find("[data-testid='atlas-surface'] [data-testid='devbook-atlas']").GetAttribute("aria-label")), Patience);
        Assert.Empty(atlas.FindAll("[data-testid='surface-window-scope-option']"));
        Assert.Empty(atlas.FindAll("[data-testid='surface-window-brain-scope-option']"));
        Assert.Empty(atlas.FindAll("[data-testid='surface-window-show-in-main']"));
    }

    [Fact]
    public async Task A_link_followed_out_of_the_Brains_own_atlas_opens_its_own_window_and_the_atlas_stays()
    {
        await using var host = new Host();
        var atlas = host.Render("atlas", "?scope=brain");
        var map = atlas.FindComponent<DevbookAtlasView>().Instance;

        await atlas.InvokeAsync(() => map.OnNavigateToNote.InvokeAsync("work/plan.md"));
        atlas.WaitForAssertion(() => Assert.Equal(["brain"], host.Windows.Focused), Patience);
        await atlas.InvokeAsync(() => map.OnOpenRepositoryChapter.InvokeAsync(new DevbookRepositoryChapter("backlog", BuildingBlocks)));
        atlas.WaitForAssertion(() => Assert.Equal(["brain", "devbook"], host.Windows.Opened.Select(opened => opened.SurfaceId)), Patience);

        Assert.Equal([new("chapter", "work/plan.md")], host.Windows.Opened[0].Query);
        Assert.Equal(("backlog", BuildingBlocks), (host.Windows.Opened[1].Query["scope"], host.Windows.Opened[1].Query["chapter"]));
        Assert.NotEmpty(atlas.FindAll("[data-testid='atlas-surface'] [data-testid='devbook-atlas']"));
    }

    /// <summary>What the window reports is what a remembered one reopens on.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_atlas_window_opened_from_the_Brain_reports_the_Brain(bool lobesAtlas)
    {
        await using var host = new Host();
        host.Navigation.SetRepositoryScope(["docs"]);
        host.TurnLobesAtlas(lobesAtlas);

        host.Render("atlas", "?scope=brain");

        Assert.Equal(("atlas", "scope=brain"), host.Windows.LastShowing);
        Assert.Equal([BrainScope.Value], host.Context.Services.GetRequiredService<TasksDesktopState>().SelectedRepositoryAliases);
    }

    /// <summary>A row of the Lobes atlas moves the window's scope without a chip; several
    /// repositories have no name in a query.</summary>
    [Fact]
    public async Task A_scope_the_atlas_itself_moves_is_what_the_window_reports()
    {
        await using var host = new Host();
        host.TurnLobesAtlas(on: true);
        var atlas = host.Render("atlas", "?scope=brain");
        var state = host.Context.Services.GetRequiredService<TasksDesktopState>();

        await atlas.InvokeAsync(() => host.Context.Services.GetRequiredService<AtlasSurfaceWiring>().ScopeTo!("docs"));
        Assert.Equal(("atlas", "scope=docs"), host.Windows.LastShowing);

        await atlas.InvokeAsync(() => state.ToggleRepositoryInScope("backlog"));
        Assert.Equal(("atlas", ""), host.Windows.LastShowing);
    }

    /// <summary>What Register repository on a ghost's card asks, before it leaves for Settings.</summary>
    [Fact]
    public async Task An_atlas_asked_for_again_in_its_own_window_keeps_the_windows_scope()
    {
        await using var host = new Host();
        host.TurnLobesAtlas(on: true);
        var atlas = host.Render("atlas", "?scope=brain");

        await atlas.InvokeAsync(() => host.Navigator.Show("atlas", Query(("layout", "ghost:elsewhere"))));

        atlas.WaitForAssertion(() => Assert.Equal(("atlas", "layout=ghost:elsewhere;scope=brain"), host.Windows.LastShowing), Patience);
    }

    /// <summary>The window's half: the head brings it forward and asks its page.</summary>
    [Fact]
    public async Task Atlas_already_open_on_another_scope()
    {
        await using var host = new Host();
        host.TurnLobesAtlas(on: true);
        var atlas = host.Render("atlas", "?scope=docs");
        var state = host.Context.Services.GetRequiredService<TasksDesktopState>();
        Assert.Equal(["docs"], state.SelectedRepositoryAliases);

        await atlas.InvokeAsync(() => host.Windows.Attached[WindowKey](new SurfaceRequest("atlas", Query(("scope", "brain")))));

        atlas.WaitForAssertion(() => Assert.Equal([BrainScope.Value], state.SelectedRepositoryAliases), Patience);
        Assert.Equal(("atlas", "scope=brain"), host.Windows.LastShowing);
        Assert.Equal("true", atlas.Find("[data-testid='surface-window-brain-scope-option']").GetAttribute("aria-pressed"));
    }

    [Fact]
    public async Task An_open_atlas_window_turns_with_the_flag_and_keeps_its_scope()
    {
        await using var host = new Host();
        var atlas = host.Render("atlas", "?scope=brain");
        Assert.NotEmpty(atlas.FindComponents<DevbookAtlasView>());

        host.TurnLobesAtlas(on: true);
        atlas.WaitForAssertion(() => Assert.NotEmpty(atlas.FindComponents<LobesAtlasTakeover>()), Patience);
        Assert.Empty(atlas.FindComponents<DevbookAtlasView>());

        host.TurnLobesAtlas(on: false);
        atlas.WaitForAssertion(() => Assert.NotEmpty(atlas.FindComponents<DevbookAtlasView>()), Patience);
        Assert.Equal(("atlas", "scope=brain"), host.Windows.LastShowing);
    }

    /// <summary>The main window's layout, on a page that has no shell, brings the shell's page
    /// back for a request; a popped-out window's layout never offers to.</summary>
    [Theory]
    [InlineData("settings/storage", "")]
    [InlineData("window/devbook", "window/devbook")]
    public async Task A_main_window_on_settings_goes_back_to_the_shell_when_a_surface_is_asked_of_it(string address, string after)
    {
        await using var host = new Host();
        host.MainShell.Dispose();
        host.RenderInLayout(address, windowKey: null, _ => { });
        var main = host.Context.Services.GetRequiredService<MainWindowSurfaces>();

        var showing = main.ShowAsync(new SurfaceRequest("tasks", Query(("entry", "42"))));
        using var shell = main.Attach(_ => Task.FromResult(true));

        Assert.Equal(after.Length == 0, await showing);
        var navigation = host.Context.Services.GetRequiredService<NavigationManager>();
        Assert.Equal(after, navigation.ToBaseRelativePath(navigation.Uri));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("settings/ai", true)]
    [InlineData("window/devbook", false)]
    public async Task Only_a_main_windows_layout_goes_to_the_address_another_window_asks_for(string address, bool goes)
    {
        await using var host = new Host();
        host.RenderInLayout(address, windowKey: null, _ => { });
        var main = host.Context.Services.GetRequiredService<MainWindowSurfaces>();

        Assert.Equal(goes, await main.GoToAsync(BrainCard));

        Assert.Equal(goes ? BrainCard : address, host.Address);
    }

    private const string BrainCard = "settings/storage#brain-folder";

    [Fact]
    public async Task The_Brain_set_up_from_its_window()
    {
        await using var host = new Host(brainSet: false);
        var wentTo = host.AttachMainPage();
        var window = host.Render("brain");
        var setUp = window.WaitForElement("[data-testid='devbook-brain-set-up']", Patience);

        await window.InvokeAsync(() => host.Address = setUp.GetAttribute("href")!);

        window.WaitForAssertion(() => Assert.Equal([BrainCard], wentTo), Patience);
        Assert.Equal(1, host.Windows.Activations);
        Assert.Equal("window/brain", host.Address);
        Assert.NotEmpty(window.FindAll("[data-testid='devbook-brain-first-use']"));

        host.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        await Task.Run(host.SetBrain, TestContext.Current.CancellationToken);

        window.WaitForAssertion(() => Assert.Contains("Work", window.FindAll(".devbook-stack__nav-item").Select(tab => tab.TextContent.Trim())), Patience);
        Assert.Empty(window.FindAll("[data-testid='devbook-brain-first-use']"));
        Assert.Equal("window/brain", host.Address);
    }

    [Fact]
    public async Task Repository_settings_from_a_Devbook_window()
    {
        const string link = "[data-testid='devbook-surface'] a[href='settings']";
        await using var host = new Host();
        var wentTo = host.AttachMainPage();
        var window = host.Render("devbook", "?scope=docs");
        window.WaitForElement("#tab-tech", Patience);
        await window.ClickAsync("#tab-tech");
        var settings = window.WaitForElement(link, Patience);
        Assert.Equal("Open repository settings", settings.TextContent);
        var address = host.Address;

        await window.InvokeAsync(() => host.Address = settings.GetAttribute("href")!);

        window.WaitForAssertion(() => Assert.Equal(["settings"], wentTo), Patience);
        Assert.Equal(1, host.Windows.Activations);
        Assert.Equal(address, host.Address);
        Assert.Equal("true", window.Find("#tab-tech").GetAttribute("aria-selected"));
        Assert.NotEmpty(window.FindAll(link));
    }

    [Fact]
    public async Task A_repository_registered_from_the_Atlas()
    {
        await using var host = new Host(lobes: LobesAtlasTakeoverTests.Sample());
        host.TurnLobesAtlas(on: true);
        var wentTo = host.AttachMainPage();
        var atlas = host.Render("atlas", "?layout=ghost:devbook-stack");
        atlas.WaitForAssertion(() => Assert.Equal("Register repository", atlas.Find("[data-testid='lobes-atlas-card-action']").TextContent.Trim()), Patience);
        var address = host.Address;

        await atlas.ClickAsync("[data-testid='lobes-atlas-card-action']");

        atlas.WaitForAssertion(() => Assert.Equal(["settings/repositories"], wentTo), Patience);
        Assert.Equal(address, host.Address);
        Assert.NotEmpty(atlas.FindComponents<LobesAtlasTakeover>());
    }

    [Theory]
    [InlineData("devbook/elsewhere", new[] { "devbook/elsewhere" }, new string[0])]
    [InlineData(BrainCard, new string[0], new[] { BrainCard })]
    public async Task A_link_followed_on_the_loopback_page_is_loaded_unless_it_is_settings(string link, string[] loaded, string[] openedInMain)
    {
        await using var host = new Host();
        var navigation = new LinkNavigation("window/rows");
        var interception = new CountingInterception();
        host.Context.Services.AddSingleton<NavigationManager>(navigation);
        host.Context.Services.AddSingleton<INavigationInterception>(interception);
        var wentTo = host.AttachMainPage();
        var page = host.Context.Render<SurfaceWindowHost>();

        await page.InvokeAsync(() => navigation.FollowLinkAsync(link));

        page.WaitForAssertion(() => Assert.Equal(openedInMain, wentTo), Patience);
        Assert.Equal(1, interception.Enabled);
        Assert.Equal(loaded, navigation.Loaded);
        Assert.NotEmpty(page.FindAll("[data-testid='rows-surface']"));
    }

    /// <summary>local ADR 0098 §5 and §10</summary>
    [Fact]
    public async Task A_surface_that_throws_on_the_loopback_page_is_tried_again_there()
    {
        await using var host = new Host();
        host.Context.Services.AddSingleton(new ShellSurface("throws", "Throws", ShellSurfaceGroup.Takeover, 91, typeof(ThrowingSurface)));
        host.Address = "window/throws";
        var page = host.Context.Render<SurfaceWindowHost>();

        await page.ClickAsync("[data-testid='throws-press']");

        page.WaitForElement("[data-testid='app-error-state']", Patience);
        Assert.Empty(page.FindAll("[data-testid='app-error-home']"));

        await page.ClickAsync("[data-testid='app-error-retry']");

        page.WaitForElement("[data-testid='throws-surface'] [data-testid='throws-press']", Patience);
        Assert.Equal("window/throws", host.Address);
    }

    /// <summary>A surface whose one button throws.</summary>
    private sealed class ThrowingSurface : ComponentBase
    {
        [Parameter]
        public IReadOnlyDictionary<string, string>? Query { get; set; }

        [Parameter]
        public EventCallback OnClose { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "button");
            builder.AddAttribute(1, "data-testid", "throws-press");
            builder.AddAttribute(2, "onclick", EventCallback.Factory.Create(this, () => throw new InvalidOperationException("The surface threw.")));
            builder.CloseElement();
        }
    }

    /// <summary>A browser's navigation as the framework hears it once interception is on: a link
    /// press is asked about first and then announced as intercepted.</summary>
    private sealed class LinkNavigation : NavigationManager
    {
        public LinkNavigation(string address) => Initialize("http://localhost/", "http://localhost/" + address);

        /// <summary>The addresses loaded as a new page, relative to the base.</summary>
        public List<string> Loaded { get; } = [];

        public async Task FollowLinkAsync(string address)
        {
            var target = ToAbsoluteUri(address).ToString();
            if (!await NotifyLocationChangingAsync(target, state: null, isNavigationIntercepted: true)) return;

            Uri = target;
            NotifyLocationChanged(isInterceptedLink: true);
        }

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            if (options.ForceLoad) Loaded.Add(ToBaseRelativePath(ToAbsoluteUri(uri).ToString()));
        }

        protected override void SetNavigationLockState(bool value)
        {
        }
    }

    private sealed class CountingInterception : INavigationInterception
    {
        public int Enabled { get; private set; }

        public Task EnableNavigationInterceptionAsync()
        {
            Enabled++;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task A_repository_added_archived_or_removed_changes_the_chips_of_an_open_window()
    {
        await using var host = new Host();
        var window = host.Render("devbook");

        Assert.IsType<Ok>(host.Settings.AddRepository(Assert.Single(GitHubSettings.ParseText("api = JSdotNet/Api").Item1)).Value);
        window.WaitForAssertion(() => Assert.Equal(["web", "backlog", "docs", "api"], Chips(window)), Patience);

        Archive(host, "web");
        window.WaitForAssertion(() => Assert.Equal(["backlog", "docs", "api"], Chips(window)), Patience);

        Assert.IsType<Ok>(host.Settings.RemoveRepository("docs").Value);
        window.WaitForAssertion(() => Assert.Equal(["backlog", "api"], Chips(window)), Patience);
    }

    [Fact]
    public async Task A_relabelled_repository_stays_the_one_the_window_shows()
    {
        await using var host = new Host();
        var window = host.Render("devbook", "?scope=docs");

        Assert.IsType<Ok>(host.Settings.SetRepositories(host.Settings.Current.Repositories
            .Select(repository => repository.Alias == "docs" ? repository with { Alias = "handbook" } : repository)).Value);

        window.WaitForAssertion(() => Assert.Equal(["handbook"], Pressed(window)), Patience);
        Assert.Equal("handbook", ShownRepository(window));
    }

    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-an-open-devbook-windows-chips-follow-the-registry</remarks>
    [Fact]
    public async Task A_relabelled_repository_keeps_its_open_architecture_chapter()
    {
        await using var host = new Host();
        var window = host.Render("devbook", $"?scope=docs&chapter={Uri.EscapeDataString(BuildingBlocks)}");
        window.WaitForAssertion(() => Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal), Patience);

        Assert.IsType<Ok>(host.Settings.SetRepositories(host.Settings.Current.Repositories
            .Select(repository => repository.Alias == "docs" ? repository with { Alias = "handbook" } : repository)).Value);

        await ArchitectureIsReadAsync(window, "handbook");
        Assert.Contains("The blocks of docs.", ChapterText(window), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_repository_picked_in_a_Devbook_window()
    {
        await using var host = new Host();
        await host.WriteElsewhereAsync("# Filed under none\n`task` `!ready`\n");
        await host.WriteElsewhereAsync("# Filed under backlog\n`task` `!ready` `repo:backlog`\n");
        using var mainWindow = host.Context.Services.CreateScope();
        var main = mainWindow.ServiceProvider.GetRequiredService<TasksDesktopState>();
        await main.InitializeAsync();
        main.SetBrainFilter();
        var window = host.Render("devbook", "?scope=docs");

        await PressAsync(window, "backlog");

        Assert.Equal("backlog", ShownRepository(window));
        Assert.True(main.BrainIsAnchor);
        Assert.Equal("Filed under none", Assert.Single(main.FilteredRows).PreviewTitle);
    }

    /// <summary>Under the shell's layout, as every head renders it: a native or served window
    /// has a key, a harness tab has none.</summary>
    [Theory]
    [InlineData("", WindowKey)]
    [InlineData("?scope=docs", WindowKey)]
    [InlineData("?scope=docs", null)]
    public async Task A_task_written_while_the_window_is_open(string address, string? windowKey)
    {
        await using var host = new Host();
        var layout = host.RenderInLayout($"window/devbook{address}", windowKey, Window("devbook"));
        Assert.Single(layout.FindAll("[data-testid='devbook-surface']"));

        await host.WriteElsewhereAsync("# Written in another window\n`task` `!ready`\n");

        // Behind whatever the write queued on the window's dispatcher.
        await layout.InvokeAsync(() => { });
        Assert.Equal(0, host.StoreCalls.Count);
    }

    /// <summary>The control of the test above: the same layout does watch the plans' tasks in
    /// the main window.</summary>
    [Fact]
    public async Task The_main_window_reads_the_tasks_as_it_opens_and_after_a_write()
    {
        await using var host = new Host();
        host.RenderInLayout("", windowKey: null, _ => { });
        await Polling.WaitUntilAsync(() => Task.FromResult(host.StoreCalls.Count > 0));
        var opened = host.StoreCalls.Count;

        await host.WriteElsewhereAsync("# Written in another window\n`task` `!ready`\n");

        await Polling.WaitUntilAsync(() => Task.FromResult(host.StoreCalls.Count > opened));
    }

    /// <summary>The control of the test above: the same window over the work does read.</summary>
    [Fact]
    public async Task A_window_on_the_work_reads_the_list_as_it_opens_and_after_a_write()
    {
        await using var host = new Host();
        var window = host.Render("rows");
        Assert.NotEqual(0, host.StoreCalls.Count);

        await host.WriteElsewhereAsync("# Written in another window\n`task` `!ready`\n");

        window.WaitForAssertion(() => Assert.Equal(["Written in another window"], Rows(window)), Patience);
    }

    [Fact]
    public async Task A_window_that_showed_the_work_before()
    {
        await using var host = new Host();
        await host.WriteElsewhereAsync("# Points at the feature\n`task` `!ready` `repo:docs`\n", Capture);
        var window = host.Render("rows");
        window.WaitForAssertion(() => Assert.Equal(["Points at the feature"], Rows(window)), Patience);

        await AskAsync(host, Query(("scope", "docs"), ("chapter", Capture)));

        window.WaitForAssertion(() => Assert.Single(window.FindComponents<DomainView>()), Patience);
        Assert.DoesNotContain("Points at the feature", window.Markup, StringComparison.Ordinal);
    }

    /// <summary>The list's state is the tab's in the web harness, where the main window can come
    /// after this one.</summary>
    [Fact]
    public async Task A_closed_window_leaves_the_list_followed()
    {
        await using var host = new Host();
        host.Render("devbook");
        var state = host.Context.Services.GetRequiredService<TasksDesktopState>();
        Assert.False(state.FollowsTaskList);

        await host.Context.DisposeComponentsAsync();

        Assert.True(state.FollowsTaskList);
    }

    /// <summary>Scenario: The Brain window opens, and The Brain window closes — what a tab reports.
    /// A harness tab has no key, and its host cannot see it close.</summary>
    [Fact]
    public async Task A_window_no_head_names_says_what_it_shows_and_that_it_went()
    {
        await using var host = new Host();
        host.RenderInLayout("window/devbook?scope=docs", windowKey: null, Window("devbook"));
        Assert.Equal(("devbook", "scope=docs"), host.Windows.LastShowing);
        Assert.Empty(host.Windows.Gone);

        await host.Context.DisposeComponentsAsync();

        Assert.Equal([string.Empty], host.Windows.Gone);
    }

    [Fact]
    public async Task A_window_turned_into_the_work_loads_the_list_it_never_read()
    {
        await using var host = new Host();
        await host.WriteElsewhereAsync("# Waiting in the store\n`task` `!ready`\n");
        var window = host.Render("devbook");

        await window.InvokeAsync(() => host.Navigator.Show("rows"));

        window.WaitForAssertion(() => Assert.Equal(["Waiting in the store"], Rows(window)), Patience);
    }

    [Fact]
    public async Task A_window_turned_back_into_the_work_shows_it_once_the_list_is_current()
    {
        await using var host = new Host();
        var window = host.Render("rows");
        await TurnIntoDevbookAsync(host, window);
        await host.WriteElsewhereAsync("# Written meanwhile\n`task` `!ready`\n");
        var held = Hold(host);

        await window.InvokeAsync(() => host.Navigator.Show("rows"));
        await Polling.WaitUntilAsync(() => Task.FromResult(host.StoreCalls.ListsHeld == 1));
        Assert.NotEmpty(window.FindAll("[data-testid='devbook-surface']"));

        held.SetResult();
        window.WaitForAssertion(() => Assert.Equal(["Written meanwhile"], Rows(window)), Patience);
    }

    [Fact]
    public async Task A_window_asked_back_to_the_Devbook_while_the_list_is_read_stays_on_the_Devbook()
    {
        await using var host = new Host();
        var window = host.Render("rows");
        await TurnIntoDevbookAsync(host, window);
        var held = Hold(host);
        await window.InvokeAsync(() => host.Navigator.Show("rows"));
        await Polling.WaitUntilAsync(() => Task.FromResult(host.StoreCalls.ListsHeld == 1));

        await AskAsync(host, Query(("scope", "backlog")));
        held.SetResult();

        var state = host.Context.Services.GetRequiredService<TasksDesktopState>();
        window.WaitForAssertion(() => Assert.Equal("backlog", ShownRepository(window)), Patience);
        await window.InvokeAsync(() => { });
        Assert.Empty(window.FindAll("[data-testid='rows-surface']"));
        Assert.False(state.FollowsTaskList);
    }

    [Fact]
    public async Task A_repository_pressed_while_the_list_is_read_stays_shown()
    {
        await using var host = new Host();
        var window = host.Render("rows");
        await TurnIntoDevbookAsync(host, window);
        var held = Hold(host);
        await window.InvokeAsync(() => host.Navigator.Show("rows"));
        await Polling.WaitUntilAsync(() => Task.FromResult(host.StoreCalls.ListsHeld == 1));
        var state = host.Context.Services.GetRequiredService<TasksDesktopState>();

        await PressAsync(window, "backlog");
        var landed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        state.Changed += () => landed.TrySetResult();
        held.SetResult();
        await landed.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);
        await window.InvokeAsync(() => { });

        Assert.Equal("backlog", ShownRepository(window));
        AssertReports(window, host, "devbook", "chapter=instructions/;scope=backlog");
        Assert.False(state.FollowsTaskList);
    }

    [Fact]
    public async Task A_window_closed_while_the_list_is_read_reports_nothing_more()
    {
        await using var host = new Host();
        var window = host.Render("rows");
        await TurnIntoDevbookAsync(host, window);
        var held = Hold(host);
        await window.InvokeAsync(() => host.Navigator.Show("rows"));
        await Polling.WaitUntilAsync(() => Task.FromResult(host.StoreCalls.ListsHeld == 1));
        var state = host.Context.Services.GetRequiredService<TasksDesktopState>();
        var landed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        state.Changed += () => landed.TrySetResult();

        await host.Context.DisposeComponentsAsync();
        held.SetResult();
        await landed.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);
        await host.Context.Renderer.Dispatcher.InvokeAsync(() => { });

        Assert.Equal("devbook", host.Windows.LastShowing?.SurfaceId);
    }

    [Fact]
    public async Task A_list_that_cannot_be_read_again_is_said_and_the_window_still_turns()
    {
        await using var host = new Host();
        var window = host.Render("rows");
        await TurnIntoDevbookAsync(host, window);
        FailLists(host);

        await window.InvokeAsync(() => host.Navigator.Show("rows"));

        window.WaitForAssertion(() => Assert.NotEmpty(window.FindAll("[data-testid='rows-surface']")), Patience);
        Assert.Equal("The task list in this window could not be refreshed: The store is gone.", Assert.Single(host.Toasts.Visible).Message);
    }

    [Fact]
    public async Task A_first_load_that_fails_on_leaving_the_Devbook_is_said()
    {
        await using var host = new Host();
        var window = host.Render("devbook");
        FailLists(host);

        await window.InvokeAsync(() => host.Navigator.Show("rows"));

        window.WaitForAssertion(
            () => Assert.Equal("The task list could not be read in this window.", Assert.Single(host.Toasts.Visible).Message),
            Patience);
    }

    [Fact]
    public async Task A_window_that_never_picked_a_repository_turns_to_another_surface_on_the_remembered_scope()
    {
        await using var host = new Host();
        host.Navigation.SetRepositoryScope(["docs"]);
        var window = host.Render("devbook");

        await window.InvokeAsync(() => host.Navigator.Show("rows"));

        window.WaitForAssertion(() => Assert.Equal(("rows", "scope=docs"), host.Windows.LastShowing), Patience);
        Assert.Equal(["docs"], Pressed(window));
    }

    private static async Task TurnIntoDevbookAsync(Host host, IRenderedComponent<SurfaceWindow> window)
    {
        var state = host.Context.Services.GetRequiredService<TasksDesktopState>();
        window.WaitForAssertion(() => Assert.True(state.HasLoaded), Patience);
        await AskAsync(host, Query(("scope", "docs")));
        window.WaitForAssertion(() => Assert.Equal("docs", ShownRepository(window)), Patience);
    }

    /// <summary>Asks the window itself for the Devbook, as its head does: a jump would open
    /// another window.</summary>
    private static Task AskAsync(Host host, Dictionary<string, string> query) =>
        host.Windows.Attached[WindowKey](new SurfaceRequest("devbook", query));

    private static RenderFragment Window(string surfaceId) => builder =>
    {
        builder.OpenComponent<SurfaceWindow>(0);
        builder.AddComponentParameter(1, nameof(SurfaceWindow.SurfaceId), surfaceId);
        builder.CloseComponent();
    };

    private static TaskCompletionSource Hold(Host host) =>
        host.StoreCalls.HoldLists = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    private static void FailLists(Host host) =>
        host.StoreCalls.Before = call =>
        {
            if (call == nameof(TaskHandlersDouble.ListAsync)) throw new IOException("The store is gone.");
        };

    private static void Archive(Host host, string alias) =>
        Assert.IsType<Ok>(host.Settings.SetRepositoryArchived(alias, archived: true).Value);

    private static Dictionary<string, string> Query(params (string Key, string Value)[] keys) =>
        keys.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private static string? Ask(IRenderedComponent<SurfaceWindow> window) =>
        window.FindAll("[data-testid='devbook-surface'] [data-testid='surface-window-ask']").SingleOrDefault()?.TextContent.Trim();

    private static string? Unknown(IRenderedComponent<SurfaceWindow> window) =>
        window.FindAll("[data-testid='devbook-surface'] [data-testid='surface-window-unknown-repository']").SingleOrDefault()?.TextContent.Trim();

    private static string? ShownRepository(IRenderedComponent<SurfaceWindow> window) =>
        window.FindComponents<DevbookPane>().SingleOrDefault()?.Instance.RepositoryAlias;

    private static string ChapterText(IRenderedComponent<SurfaceWindow> window) =>
        window.Find("[data-testid='arc42-chapter-file'] .file-view__body").TextContent;

    private static string NoteText(IRenderedComponent<SurfaceWindow> window) =>
        window.Find("[data-testid='brain-note']").TextContent;

    /// <summary>What the window reports is what a remembered one reopens on.</summary>
    private static void AssertReports(IRenderedComponent<SurfaceWindow> window, Host host, string surface, string query) =>
        window.WaitForAssertion(() => Assert.Equal((surface, query), host.Windows.LastShowing), Patience);

    /// <summary>Waits until the open tab says its folder cannot be read, and that render is
    /// done, so a report of it would have been made.</summary>
    private static async Task UnreadableAsync(IRenderedComponent<SurfaceWindow> window)
    {
        window.WaitForAssertion(() => Assert.True(
            window.FindAll(".devbook-menu__item--unavailable").Count > 0
            || window.FindAll("[data-testid='arc42-devbook-panel'] .devbook-empty").Count > 0), Patience);
        await window.InvokeAsync(() => { });
    }

    /// <summary>As <see cref="UnreadableAsync"/>, on a tab whose menu the pane itself draws: that
    /// row shows only once the pane has read its menu.</summary>
    private static async Task UnreadableTabAsync(IRenderedComponent<SurfaceWindow> window, string tab)
    {
        await PressTabAsync(window, tab);
        window.WaitForElement(".devbook-menu__item--unavailable", Patience);
        await window.InvokeAsync(() => { });
    }

    private static async Task PressTabAsync(IRenderedComponent<SurfaceWindow> window, string tab)
    {
        window.WaitForElement(tab, Patience);
        await window.InvokeAsync(() => window.Find(tab).ClickAsync(new MouseEventArgs()));
    }

    /// <summary>Presses the first of <paramref name="selector"/> that reads
    /// <paramref name="text"/>.</summary>
    private static async Task PressAsync(IRenderedComponent<SurfaceWindow> window, string selector, string text)
    {
        window.WaitForAssertion(() => Assert.Contains(window.FindAll(selector), Reads), Patience);
        await window.InvokeAsync(() => window.FindAll(selector).First(Reads).ClickAsync(new MouseEventArgs()));

        bool Reads(AngleSharp.Dom.IElement element) => element.TextContent.Contains(text, StringComparison.Ordinal);
    }

    /// <summary>Waits for the Architecture panel to have read the folder of <paramref name="alias"/>.
    /// Checked in one turn of the renderer: between turns the panel can have the alias while the
    /// last repository's chapter is still drawn.</summary>
    private static Task ArchitectureIsReadAsync(IRenderedComponent<SurfaceWindow> window, string alias) =>
        Polling.WaitUntilAsync(() => window.InvokeAsync(() =>
            window.FindComponents<Arc42DevbookPanel>().SingleOrDefault()?.Instance.RepositoryAlias == alias
            && window.FindAll("[data-testid='arc42-loading']").Count == 0
            && window.FindAll("[data-testid='arc42-chapter-file']").Count == 1));

    private static string[] Rows(IRenderedComponent<SurfaceWindow> window) =>
        [.. window.FindAll("[data-testid='rows-surface'] [data-testid='rows-row']").Select(row => row.TextContent.Trim())];

    /// <summary>Found and pressed in one turn of the renderer, because the pane is still
    /// landing its reads.</summary>
    private static Task PressAsync(IRenderedComponent<SurfaceWindow> window, string alias) =>
        window.InvokeAsync(() => PressChipAsync(window, alias));

    private static Task PressChipAsync(IRenderedComponent<SurfaceWindow> window, string alias) =>
        window.FindAll("[data-testid='surface-window-scope-option']")
            .Single(chip => chip.TextContent.Trim() == alias)
            .ClickAsync(new MouseEventArgs());

    private static string[] Chips(IRenderedComponent<SurfaceWindow> window) =>
        [.. window.FindAll("[data-testid='surface-window-scope-option']").Select(chip => chip.TextContent.Trim())];

    private static string[] Pressed(IRenderedComponent<SurfaceWindow> window) =>
        [.. window.FindAll("[data-testid='surface-window-scope-option'][aria-pressed='true']").Select(chip => chip.TextContent.Trim())];

    /// <summary>A search that finds one chapter, whatever is asked.</summary>
    private sealed class CaptureSearch : IDevbookSearch
    {
        public DevbookSearchAnswer Search(string? query, string? repositoryAlias = null, string? scope = null, int limit = 30) =>
            DevbookSearchAnswer.For([new DevbookSearchHit(new DevbookChapterAddress(".devbook/domain/tasks/features.md", "capture", "Capture", "domain"), "Write a task down.", 1)]);
    }

    /// <summary>The shell's window over the real Devbook surface, a real registry and a real
    /// task store whose every read by a window is counted.</summary>
    private sealed class Host : IAsyncDisposable
    {
        private readonly DevbookPaneBrainHarness _harness;
        private readonly TaskChangeNotice _written = new();
        private readonly WorkspaceSettingsStore _workspace;

        public Host(string[]? repositories = null, bool unreadableRegistry = false, bool brainSet = true, DevbookLobesGraph? lobes = null)
        {
            _harness = brainSet ? DevbookPaneBrainHarness.Create() : DevbookPaneBrainHarness.Create(brainFolder: null);
            _workspace = Registered<WorkspaceSettingsStore>();
            Settings = unreadableRegistry ? UnreadableRegistry() : Registered<GitHubSettingsStore>();
            if (!unreadableRegistry) Register(repositories ?? ["web = JSdotNet/Web", "backlog = JSdotNet/Backlog", "docs = JSdotNet/Docs"]);

            var services = Context.Services;
            if (lobes is not null) services.AddSingleton<IDevbookLobesSource>(new LobesAtlasTakeoverTests.FixedLobes(lobes));
            if (unreadableRegistry) services.AddSingleton(Settings);
            services.AddShellSurfaces();
            services.AddSingleton(new ShellSurface("rows", "Rows", ShellSurfaceGroup.Takeover, 90, typeof(RowsSurface), QueryKeys: ["scope"]));
            services.AddSingleton<IShellWindows>(Windows);
            var main = new MainWindowSurfaces();
            MainShell = main.Attach(request =>
            {
                MainWindowRequests.Add(request);
                return Task.FromResult(true);
            });
            services.AddSingleton(main);
            services.AddSingleton<IShellNavigation>(Navigation = new ShellNavigationStore(Path.Combine(_harness.Root, "shell", "shell-navigation.json")));
            services.AddScoped(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
            services.AddSingleton<TechnologyDevbookService>();
            services.AddSingleton<TechnologyDocumentProvider>();
            TasksTestHost.AddToastChannel(services);
            var gitHub = new GitHubIntegration(Settings, new StubGitHubClient(), new StubProbe());
            services.AddScoped(_ => TasksTestHost.StateFor(_workspace, gitHub, storeCalls: StoreCalls, taskWrites: _written));
            AddLayout(services, gitHub);
        }

        public BunitContext Context => _harness.Context;

        public GitHubSettingsStore Settings { get; }

        public ShellNavigationStore Navigation { get; }

        public RecordingShellWindows Windows { get; } = new();

        /// <summary>The main window's shell; disposed once that window is on Settings.</summary>
        public IDisposable MainShell { get; }

        /// <summary>What the main window was asked to show.</summary>
        public List<SurfaceRequest> MainWindowRequests { get; } = [];

        /// <summary>The window's own address, relative to the base. Set as a press on a link sets it.</summary>
        public string Address
        {
            get
            {
                var navigation = Context.Services.GetRequiredService<NavigationManager>();
                return navigation.ToBaseRelativePath(navigation.Uri);
            }
            set => Context.Services.GetRequiredService<NavigationManager>().NavigateTo(value);
        }

        /// <summary>Attaches a main window's page.</summary>
        /// <returns>The addresses it is sent to.</returns>
        public IReadOnlyCollection<string> AttachMainPage()
        {
            var wentTo = new System.Collections.Concurrent.ConcurrentQueue<string>();
            Context.Services.GetRequiredService<MainWindowSurfaces>().AttachPage(address =>
            {
                wentTo.Enqueue(address);
                return Task.CompletedTask;
            });
            return wentTo;
        }

        /// <summary>Sets the Brain folder, as Settings in the main window does.</summary>
        public void SetBrain()
        {
            _harness.Settings.TrySetBrainFolder(_harness.BrainFolder);
            _harness.Brain.NotifyContentChanged();
        }

        public void AddBrainSetup() =>
            Context.Services.AddSingleton<IBrainSetup>(new BrainSetupReader(_harness.Brain, new BrainFolderSetup(_ => null)));

        public void WriteNote(string path, string content) => _harness.WriteNote(path, content);

        /// <summary>Takes a clone's folder off the disk, as an unmounted drive does.</summary>
        public void TakeCloneAway(string alias) => MoveClone(alias, alias + "-away");

        public void BringCloneBack(string alias) => MoveClone(alias + "-away", alias);

        public void TakeFolderAway(string alias, string folder) =>
            MoveClone($"{alias}/{folder}", $"{alias}/{folder}-away");

        public void BringFolderBack(string alias, string folder) =>
            MoveClone($"{alias}/{folder}-away", $"{alias}/{folder}");

        /// <summary>Holds the menu load of a repository with this review folder until the
        /// returned source is set.</summary>
        public TaskCompletionSource HoldMenuAt(string reviewFolder)
        {
            var menu = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _harness.RepositoryFolders.HeldListing = (DevbookTabKeys.ReviewTabKey(reviewFolder), menu.Task);
            return menu;
        }

        /// <summary>Has the menu read again, and returns once that load waits as
        /// <see cref="HoldMenuAt"/> says.</summary>
        public async Task<TaskCompletionSource> ReloadMenuHeldAtAsync(string reviewFolder)
        {
            var menu = HoldMenuAt(reviewFolder);
            _harness.RepositoryFolders.NotifyContentChanged();
            await Polling.WaitUntilAsync(() => Task.FromResult(_harness.RepositoryFolders.ListingsHeld > 0));
            return menu;
        }

        /// <summary>Turns off every devbook folder of a repository but these.</summary>
        public void ShowFolders(string alias, params string[] keys)
        {
            foreach (var folder in DevbookFolderSetting.Defaults())
            {
                Assert.IsType<Ok>(Settings.SetDevbookFolder(alias, folder.Key, keys.Contains(folder.Key), path: null).Value);
            }
        }

        private void MoveClone(string from, string to)
        {
            // Windows refuses to move a folder while the pane still reads a file in it.
            var moved = SpinWait.SpinUntil(() => TryMove(Path.Combine(_harness.Root, "clones", from), Path.Combine(_harness.Root, "clones", to)), Patience);
            Assert.True(moved, $"The clone {from} could not be moved.");
            _harness.RepositoryFolders.NotifyContentChanged();
        }

        private static bool TryMove(string from, string to)
        {
            try
            {
                Directory.Move(from, to);
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>Lists review folders for a repository, each with a page, and the last with
        /// a second.</summary>
        public void AddReviewFolders(string alias, params string[] folders)
        {
            foreach (var folder in folders)
            {
                Write(Path.Combine(_harness.Root, "clones", alias), $"{folder}/alpha.md", "# Alpha\n\nThe alpha guide.\n");
            }

            Write(Path.Combine(_harness.Root, "clones", alias), $"{folders[^1]}/inner.md", "# Inner\n\nThe inner page.\n");

            Assert.IsType<Ok>(Settings.SetRepositories(Settings.Current.Repositories.Select(repository =>
                repository.Alias == alias ? repository with { ReviewFolders = [.. folders] } : repository)).Value);
        }

        /// <summary>Two design documents, and the reader of that folder.</summary>
        public void WriteDesign(string alias)
        {
            Context.Services.AddSingleton<DesignDevbookProvider>();
            Write(Path.Combine(_harness.Root, "clones", alias), ".devbook/design/color-scheme.md", "# Colours\n\n## Palette\n\nThe colours.\n");
            Write(Path.Combine(_harness.Root, "clones", alias), ".devbook/design/interaction-guidelines.md", "# Interactions\n\n## Rules\n\nThe interactions.\n");
        }

        /// <summary>Two pages in every folder a tab reads, each naming the repository it is of, and
        /// the readers of those folders.</summary>
        public void WritePages(string alias)
        {
            Context.Services.AddSingleton<DesignDevbookProvider>();
            Context.Services.AddSingleton<AiDevbookProvider>();
            AddReviewFolders(alias, "defaults");

            var clone = Path.Combine(_harness.Root, "clones", alias);
            foreach (var (first, second) in new[]
            {
                (".devbook/design/color-scheme.md", ".devbook/design/interaction-guidelines.md"),
                (".devbook/ai/adoption-map.md", ".devbook/ai/01-specify.md"),
                (".github/instructions/first.instructions.md", ".github/instructions/second.instructions.md"),
                ("defaults/alpha.md", "defaults/inner.md"),
            })
            {
                Write(clone, first, $"# First page\n\n## Opening\n\nThe first page of {alias}.\n");
                Write(clone, second, $"# Second page\n\n## Opening\n\nThe second page of {alias}.\n");
            }

            // The unit pages draw a chapter by its type.
            Write(clone, ".devbook/domain/tasks/domain.md", $"# First page\n\n```meta\ntype: domain\n```\n\n## Opening\n\n```meta\ntype: aggregate\n```\n\nThe first page of {alias}.\n");
            Write(clone, ".devbook/domain/tasks/features.md", $"# Second page\n\n```meta\ntype: features\n```\n\n## Opening\n\n```meta\ntype: feature\n```\n\nThe second page of {alias}.\n");
        }

        /// <summary>Says the folders' content was replaced, as a pull does.</summary>
        public void AnnounceNewContent() => _harness.RepositoryFolders.NotifyContentChanged();

        public void WritePage(string alias, string path, string content) =>
            Write(Path.Combine(_harness.Root, "clones", alias), path, content);

        public string ReadFile(string alias, string path)
        {
            using var stream = new FileStream(Path.Combine(_harness.Root, "clones", alias, path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        /// <summary>Keeps every menu read of <paramref name="alias"/> out until the answer is set.</summary>
        public TaskCompletionSource HoldMenuOf(string alias)
        {
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _harness.RepositoryFolders.BeforeListing = asked => asked == alias ? held.Task : Task.CompletedTask;
            return held;
        }

        public TaskCompletionSource HoldArchitectureOf(string alias)
        {
            var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _harness.RepositoryFolders.BeforeContent = (key, asked) => key == ".arc42" && asked == alias ? held.Task : Task.CompletedTask;
            return held;
        }

        public void WriteTechnology(string alias)
        {
            Write(Path.Combine(_harness.Root, "clones", alias), ".devbook/tech/technology-graph.md", "# Technology graph\n");
            Write(Path.Combine(_harness.Root, "clones", alias), ".devbook/tech/shared.md", TechnologyLayer(".NET", alias));
        }

        /// <summary>A layer file with one technology.</summary>
        public static string TechnologyLayer(string technology, string alias) =>
            $"# Shared\n\n```meta\ntype: layer\n```\n\n## {technology}\n\n```meta\ntype: runtime\n```\n\nThe runtime of {alias}.\n";

        /// <summary>A C4 model beside the architecture chapters, and the store that reads it.</summary>
        public void WriteModel(string alias)
        {
            Context.Services.AddSingleton<C4DevbookStore>();
            Write(Path.Combine(_harness.Root, "clones", alias), ".devbook/architecture/workspace.dsl", """
                workspace "Backlog" {
                    model {
                        app = softwareSystem "Backlog" { desktop = container "Desktop App" }
                    }
                    views {
                        systemLandscape "landscape" "Landscape" { include * }
                        container app "containers" "Containers" { include * }
                    }
                }
                """);
        }

        /// <summary>Two C4 fences in a chapter and no workspace, and the store that reads them.</summary>
        public void WriteDerivedModel(string alias)
        {
            Context.Services.AddSingleton<C4DevbookStore>();
            Write(Path.Combine(_harness.Root, "clones", alias), BuildingBlocks, """
                # Building block view

                ```mermaid
                C4Context
                    title Finance context
                    System(finance, "Finance")
                ```

                ```mermaid
                C4Container
                    title Containers
                    Container(orders, "Orders")
                ```

                """);
        }

        public void TurnEditingOn() =>
            ((AppFeatureSettingsStore)Context.Services.GetRequiredService<IAppFeatureSettings>()).SetEnabled(DevbookFeatures.Editing, true);

        public void TurnLobesAtlas(bool on) =>
            ((AppFeatureSettingsStore)Context.Services.GetRequiredService<IAppFeatureSettings>()).SetEnabled(DevbookFeatures.LobesAtlas, on);

        /// <summary>The calls the windows' lists make; a write made elsewhere is not among them.</summary>
        public TaskStoreCalls StoreCalls { get; } = new();

        public ToastChannel Toasts => Context.Services.GetRequiredService<ToastChannel>();

        public ISurfaceNavigator Navigator => Context.Services.GetRequiredService<ISurfaceNavigator>();

        public IRenderedComponent<SurfaceWindow> Render(string surfaceId, string query = "")
        {
            Context.Services.GetRequiredService<NavigationManager>().NavigateTo($"window/{surfaceId}{query}");
            return Context.Render<SurfaceWindow>(parameters => parameters
                .Add(window => window.SurfaceId, surfaceId)
                .AddCascadingValue(SurfaceWindowRoute.WindowKeyCascade, WindowKey));
        }

        /// <summary>The shell's layout around <paramref name="page"/>, at <paramref name="address"/>.</summary>
        public IRenderedComponent<MainLayout> RenderInLayout(string address, string? windowKey, RenderFragment page)
        {
            Context.Services.GetRequiredService<NavigationManager>().NavigateTo(address);
            return Context.Render<MainLayout>(parameters =>
            {
                parameters.Add(layout => layout.Body, page);
                if (windowKey is not null) parameters.AddCascadingValue(SurfaceWindowRoute.WindowKeyCascade, windowKey);
            });
        }

        /// <summary>Writes a task off the renderer's thread, as another window or the MCP server
        /// does, pointing at <paramref name="reference"/> when one is given.</summary>
        public Task WriteElsewhereAsync(string text, string? reference = null) => Task.Run(async () =>
        {
            using var elsewhere = TasksTestHost.StateFor(_workspace, new GitHubIntegration(Settings, new StubGitHubClient(), new StubProbe()), taskWrites: _written);
            await elsewhere.InitializeAsync();
            elsewhere.NewRow();
            var row = elsewhere.Rows[^1];
            elsewhere.OnRawTextInput(row, text);
            await elsewhere.EndEditAsync(row);
            if (reference is not null) await elsewhere.SetDevbookReferencesAsync(row, [reference]);
        }, TestContext.Current.CancellationToken);

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            TestDatabases.Release(_harness.Root);
            await _harness.DisposeAsync();
        }

        /// <summary>What the layout draws beside the page, and the finished plans its watch
        /// reads, over the counted use cases.</summary>
        private void AddLayout(IServiceCollection services, GitHubIntegration gitHub)
        {
            services.AddSingleton<IAppUpdateService>(new UnsupportedAppUpdateService(currentVersion: "1.2.3"));
            services.AddSingleton(new FeedbackReporter(new GitHubIssueFiling(gitHub)));
            services.AddSingleton<FeedbackReportChannel>();

            var planning = TasksTestHost.PlanningFor(_workspace);
            var workChanges = TasksTestHost.WorkChanges();
            _written.Changed += workChanges.Raise;
            services.AddSingleton<IRoadmapWorkChanges>(workChanges);
            services.AddSingleton(planning.Services.GetRequiredService<IPlanChangeNotice>());
            services.AddScoped<IRoadmapProjectNoteArchive>(_ => planning.Create<RoadmapProjectNoteArchive>(
                new RoadmapItemRollupService(StoreCalls.Watch(TasksTestHost.EntriesFor(_workspace)), () => _workspace.RootDirectory),
                Navigation));
        }

        private T Registered<T>() =>
            Context.Services.Select(descriptor => descriptor.ImplementationInstance).OfType<T>().Single();

        /// <summary>Points <paramref name="alias"/> at the clone of <paramref name="owner"/>.</summary>
        public void ShareClone(string owner, string alias)
        {
            var clone = Settings.Current.Repositories.Single(repository => repository.Alias == owner).CloneDirectory;
            Assert.IsType<Ok>(Settings.SetRepositories(Settings.Current.Repositories
                .Select(repository => repository.Alias == alias ? repository with { CloneDirectory = clone } : repository)).Value);
        }

        private void Register(string[] repositories)
        {
            var (parsed, errors) = GitHubSettings.ParseText(string.Join('\n', repositories));
            Assert.Empty(errors);
            Assert.IsType<Ok>(Settings.SetRepositories(parsed.Select(repository => repository with
            {
                CloneDirectory = WriteClone(repository.Alias),
                DevbookFolders = DevbookFolderSetting.Defaults(),
            })).Value);
        }

        private GitHubSettingsStore UnreadableRegistry()
        {
            var folder = Path.Combine(_harness.Root, "unreadable");
            Write(folder, $"{GitHubSettingsStore.RegistryFolderName}/{GitHubSettingsStore.RegistryFileName}", "{ not json");
            return new GitHubSettingsStore(Path.Combine(folder, "github.json"));
        }

        private string WriteClone(string alias)
        {
            var clone = Path.Combine(_harness.Root, "clones", alias);
            Write(clone, ".devbook/architecture/01-introduction-and-goals.md", "# Introduction\n");
            Write(clone, BuildingBlocks, $"# Building block view\n\nThe blocks of {alias}.\n");
            Write(clone, ".devbook/domain/tasks/domain.md", "# Tasks\n\n```meta\ntype: domain\n```\n\n## Task\n\n```meta\ntype: aggregate\n```\n\nAn item.\n");
            Write(clone, ".devbook/domain/tasks/features.md", "# Features\n\n```meta\ntype: features\n```\n\n## Capture\n\n```meta\ntype: feature\n```\n\nWrite a task down.\n");
            return clone;
        }

        private static void Write(string root, string relativePath, string content)
        {
            var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }
    }

    /// <summary>A surface that draws the titles of the window's list, as Tasks does.</summary>
    private sealed class RowsSurface : ComponentBase
    {
        [Inject]
        private TasksDesktopState State { get; set; } = default!;

        [Parameter]
        public IReadOnlyDictionary<string, string>? Query { get; set; }

        [Parameter]
        public EventCallback OnClose { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            foreach (var row in State.Rows)
            {
                builder.OpenElement(0, "p");
                builder.AddAttribute(1, "data-testid", "rows-row");
                builder.AddContent(2, row.PreviewTitle);
                builder.CloseElement();
            }
        }
    }
}
