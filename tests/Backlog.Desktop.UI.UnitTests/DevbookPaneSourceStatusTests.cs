using Backlog.Infrastructure.GitHub;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Switching the source has to be discoverable even when it changes nothing on
/// screen. A clone and a branch at the same commit hold the same files, so the
/// panels re-read and draw the same chapters. A sentence under the strip once
/// said what was being read, and took a line of the pane for an information
/// message; the source field's tooltip says it now, and these assert it on the
/// rendered markup — and that no row comes back.
/// </summary>
public sealed class DevbookPaneSourceStatusTests
{
    [Fact]
    public async Task The_source_field_says_what_it_reads_in_its_tooltip()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));
        Assert.Equal("Reading the local clone. Devbook can be edited here.", SourceInput(component).GetAttribute("title"));
    }

    [Fact]
    public async Task Switching_to_a_branch_puts_the_snapshot_sentence_in_the_source_tooltip()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        CommitSource(component, DevbookSourceSelection.DefaultBranchLabel);

        component.WaitForAssertion(() => Assert.StartsWith(
            "Reading the default branch as a read-only snapshot.",
            SourceInput(component).GetAttribute("title"),
            StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='devbook-source-status']"));
    }

    [Fact]
    public async Task Switching_back_to_the_clone_puts_the_clone_sentence_in_the_source_tooltip()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        CommitSource(component, DevbookSourceSelection.DefaultBranchLabel);
        component.WaitForAssertion(() => Assert.StartsWith(
            "Reading the default branch as a read-only snapshot.",
            SourceInput(component).GetAttribute("title"),
            StringComparison.Ordinal));

        CommitSource(component, DevbookSourceSelection.LocalFolderLabel);

        component.WaitForAssertion(() => Assert.Equal(
            "Reading the local clone. Devbook can be edited here.",
            SourceInput(component).GetAttribute("title")));
        Assert.Empty(component.FindAll("[data-testid='devbook-source-status']"));
    }

    /// <summary>The Factory's page reads the clone, else the default branch, whatever the
    /// picker says (.devbook/domain/factory/features.md#in-the-devbook).</summary>
    [Fact]
    public async Task The_source_picker_leaves_the_factory_page_alone()
    {
        await using var harness = CreateHarness();
        var configurations = harness.Context.Services.AddFactoryPage();
        harness.Context.Services.SetFactory(true);
        var component = harness.Render().OpenSection("factory");
        var source = component.WaitForElement("[data-testid='factory-source']").TextContent;
        var reads = configurations.Reads;

        CommitSource(component, DevbookSourceSelection.DefaultBranchLabel);

        component.WaitForAssertion(() => Assert.StartsWith(
            "Reading the default branch as a read-only snapshot.",
            SourceInput(component).GetAttribute("title"),
            StringComparison.Ordinal));
        Assert.Equal("true", component.Find("#tab-factory").GetAttribute("aria-selected"));
        Assert.Equal(".devbook/factory.json at 0123456 in the clone", source);
        Assert.Equal(source, component.Find("[data-testid='factory-source']").TextContent);
        Assert.Equal(reads, configurations.Reads);
    }

    // --- Searching and typing a branch ----------------------------------------

    /// <summary>A name the repository does not have is refused where it was
    /// typed: the reason beside the field, the field back on the source being
    /// read, and the source itself untouched.</summary>
    [Fact]
    public async Task Typing_an_unknown_branch_says_so_and_leaves_the_source_alone()
    {
        await using var harness = CreateHarness(branches: ["main", "claude/search-picker"]);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        CommitSource(component, "no-such-branch");

        component.WaitForAssertion(() =>
        {
            Assert.Equal(
                "No branch named \"no-such-branch\" in JSdotNet/Backlog.",
                component.Find("[data-testid='devbook-source-error']").TextContent.Trim());
            Assert.Equal(DevbookSourceSelection.LocalFolderLabel, SourceInput(component).GetAttribute("value"));
        });

        Assert.Equal(DevbookSourceKind.LocalFolder, harness.Settings.Current.Find(harness.RepositoryAlias)!.DevbookSource);
    }

    /// <summary>Refused while a branch is being read, the field goes back to that
    /// branch's name, and the reason sits under the strip rather than on it — a
    /// sentence on the strip squeezed the field to an empty sliver and the tabs into
    /// one column.</summary>
    [Fact]
    public async Task A_refusal_on_a_branch_puts_the_branch_back_and_says_why_under_the_strip()
    {
        await using var harness = CreateHarness(branches: ["main", "release/2.0"]);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        CommitSource(component, "release/2.0");
        component.WaitForAssertion(() => Assert.Equal("release/2.0", SourceInput(component).GetAttribute("value")));

        CommitSource(component, "no-such-branch");

        component.WaitForAssertion(() =>
        {
            Assert.Equal("release/2.0", SourceInput(component).GetAttribute("value"));
            Assert.Equal(
                "No branch named \"no-such-branch\" in JSdotNet/Backlog.",
                component.Find("[data-testid='devbook-source-error']").TextContent.Trim());
        });

        Assert.Empty(component.FindAll(".devbook-stack__strip [data-testid='devbook-source-error']"));
        Assert.Equal("release/2.0", harness.Settings.Current.Find(harness.RepositoryAlias)!.DevbookBranch);
    }

    /// <summary>Nobody has to load the list before naming a branch: the name is
    /// checked against the list the pane fetches for it.</summary>
    [Fact]
    public async Task Typing_a_branch_before_the_list_is_loaded_fetches_it_and_switches()
    {
        await using var harness = CreateHarness(branches: ["main", "release/2.0"]);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        CommitSource(component, "RELEASE/2.0");

        component.WaitForAssertion(() =>
        {
            Assert.StartsWith(
                "Reading release/2.0 as a read-only snapshot.",
                SourceInput(component).GetAttribute("title"),
                StringComparison.Ordinal);
            Assert.Equal("release/2.0", SourceInput(component).GetAttribute("value"));
        });

        Assert.Equal("release/2.0", harness.Settings.Current.Find(harness.RepositoryAlias)!.DevbookBranch);
    }

    /// <summary>The list stops at a ceiling and was fetched a while ago, so a
    /// typed name it lacks is asked of GitHub before it is refused — and, being
    /// there, is switched to and joins the list.</summary>
    [Fact]
    public async Task Typing_a_branch_the_list_lacks_asks_github_and_switches()
    {
        const string Branch = "inbox-redesign/inbox-dialogs-over-panes";
        await using var harness = CreateHarness(
            branches: ["main"],
            heads: new(StringComparer.Ordinal) { [Branch] = new GitHubBranchHead(Branch, "abc123") });

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        CommitSource(component, Branch);

        component.WaitForAssertion(() =>
        {
            Assert.StartsWith(
                $"Reading {Branch} as a read-only snapshot.",
                SourceInput(component).GetAttribute("title"),
                StringComparison.Ordinal);
            Assert.Equal(Branch, SourceInput(component).GetAttribute("value"));
            Assert.Empty(component.FindAll("[data-testid='devbook-source-error']"));
        });

        Assert.Equal(Branch, harness.Settings.Current.Find(harness.RepositoryAlias)!.DevbookBranch);
        Assert.Contains(Branch, harness.Context.Services.GetRequiredService<DevbookSourceSelection>()
            .Suggestions(harness.RepositoryAlias, "dialogs").Select(option => option.Value));
    }

    [Fact]
    public async Task Typing_narrows_the_list_to_the_branches_that_match()
    {
        await using var harness = CreateHarness(branches: ["main", "claude/search-picker", "codex/fix-search", "release/2.0"]);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        component.WaitForAssertion(() => Assert.True(harness.Context.Services.GetRequiredService<DevbookSourceSelection>().HasBranches(harness.RepositoryAlias)));

        SourceInput(component).Input("search");
        SourceInput(component).Click();

        component.WaitForAssertion(() => Assert.Equal(
            ["claude/search-picker", "codex/fix-search"],
            OptionNames(component)));
    }

    /// <summary>Enter on the field as it stands commits the source already being
    /// read. That is no switch, so nothing is refused.</summary>
    [Fact]
    public async Task Committing_the_source_already_read_says_nothing()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        CommitSource(component, DevbookSourceSelection.LocalFolderLabel);

        component.WaitForAssertion(() => Assert.Equal(DevbookSourceSelection.LocalFolderLabel, SourceInput(component).GetAttribute("value")));
        Assert.Empty(component.FindAll("[data-testid='devbook-source-error']"));
    }

    /// <summary>Leaving the field after typing part of a name abandons the search:
    /// nothing is fetched, nothing switches, and nothing is said.</summary>
    [Fact]
    public async Task Leaving_the_field_mid_search_fetches_nothing_and_switches_nothing()
    {
        await using var harness = CreateHarness(branches: ["main", "copilot/fix"]);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        SourceInput(component).Input("copil");
        SourceInput(component).Change("copil");

        component.WaitForAssertion(() =>
            Assert.Equal(DevbookSourceSelection.LocalFolderLabel, SourceInput(component).GetAttribute("value")));
        Assert.Empty(component.FindAll("[data-testid='devbook-source-error']"));
        Assert.Equal(0, harness.Catalog.Listings);
        Assert.Equal(DevbookSourceKind.LocalFolder, harness.Settings.Current.Find(harness.RepositoryAlias)!.DevbookSource);
    }

    /// <summary>Leaving the field on text that already names a source is a
    /// finished choice, and is taken.</summary>
    [Fact]
    public async Task Leaving_the_field_on_a_named_source_switches_to_it()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        SourceInput(component).Change(DevbookSourceSelection.DefaultBranchLabel);

        component.WaitForAssertion(() => Assert.StartsWith(
            "Reading the default branch as a read-only snapshot.",
            SourceInput(component).GetAttribute("title"),
            StringComparison.Ordinal));
        Assert.Equal(0, harness.Catalog.Listings);
    }

    /// <summary>Leaving an emptied field must not read as choosing the default branch.</summary>
    [Fact]
    public async Task Leaving_an_emptied_field_switches_nothing()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        SourceInput(component).Input(string.Empty);
        component.WaitForAssertion(() => Assert.Equal(string.Empty, SourceInput(component).GetAttribute("value") ?? string.Empty));
        SourceInput(component).Change(string.Empty);

        component.WaitForAssertion(() =>
            Assert.Equal(DevbookSourceSelection.LocalFolderLabel, SourceInput(component).GetAttribute("value")));
        Assert.Empty(component.FindAll("[data-testid='devbook-source-error']"));
        Assert.Equal(DevbookSourceKind.LocalFolder, harness.Settings.Current.Find(harness.RepositoryAlias)!.DevbookSource);
    }

    [Fact]
    public async Task Escape_abandons_a_search_and_the_list_offers_every_source_again()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        SourceInput(component).Input("no such branch");
        SourceInput(component).KeyDown(new KeyboardEventArgs { Key = "Escape" });
        component.WaitForAssertion(() =>
            Assert.Equal(DevbookSourceSelection.LocalFolderLabel, SourceInput(component).GetAttribute("value")));

        SourceInput(component).Click();

        component.WaitForAssertion(() => Assert.Equal(
            [DevbookSourceSelection.DefaultBranchLabel, DevbookSourceSelection.LocalFolderLabel, DevbookSourceSelection.RefreshBranchesLabel],
            OptionNames(component)));
    }

    [Fact]
    public async Task Entering_an_emptied_field_switches_nothing_and_fetches_nothing()
    {
        await using var harness = CreateHarness(branches: ["main"]);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        CommitSource(component, "   ");

        component.WaitForAssertion(() =>
            Assert.Equal(DevbookSourceSelection.LocalFolderLabel, SourceInput(component).GetAttribute("value")));
        Assert.Empty(component.FindAll("[data-testid='devbook-source-error']"));
        Assert.Equal(0, harness.Catalog.Listings);
    }

    /// <summary>The field's own text is no filter, so a click in it offers every
    /// source rather than only the one already being read.</summary>
    [Fact]
    public async Task A_click_in_the_untouched_field_lists_every_source()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        SourceInput(component).Click();

        component.WaitForAssertion(() => Assert.Equal(
            [DevbookSourceSelection.DefaultBranchLabel, DevbookSourceSelection.LocalFolderLabel, DevbookSourceSelection.RefreshBranchesLabel],
            OptionNames(component)));
    }

    /// <summary>The names the open list shows, without the counts and section
    /// names each row carries beside its name.</summary>
    private static List<string> OptionNames(IRenderedComponent<DevbookPane> component) =>
        [.. component.FindAll("[data-testid='devbook-source-select-list'] [role=option] .devbook-stack__source-name").Select(name => name.TextContent.Trim())];

    private static AngleSharp.Dom.IElement SourceInput(IRenderedComponent<DevbookPane> component) =>
        component.Find("[data-testid='devbook-source-select'] input");

    /// <summary>Types the text into the source field and presses Enter, which
    /// commits what was typed while no option is highlighted.
    /// Each event is found and raised on the renderer's dispatcher, so the
    /// overview landing in the background cannot re-render between the find and
    /// the raise and leave the handler id stale.</summary>
    private static void CommitSource(IRenderedComponent<DevbookPane> component, string text)
    {
        component.InvokeAsync(() => SourceInput(component).Input(text)).GetAwaiter().GetResult();
        component.InvokeAsync(() => SourceInput(component).KeyDown(new KeyboardEventArgs { Key = "Enter" })).GetAwaiter().GetResult();
    }

    private static Harness CreateHarness(List<string>? branches = null, Dictionary<string, GitHubBranchHead>? heads = null)
    {
        var temp = new TemporaryDirectory("backlog-devbook-pane-source-status-tests");
        var root = temp.Path;
        var clone = Path.Combine(root, "clone");
        Write(clone, ".github/instructions/already-here.instructions.md", "---\napplyTo: \"**\"\n---\n\n# Already here\n");
        Write(clone, ".arc42/01-introduction-and-goals.md", "# Introduction\n");

        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var featureSettings = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));


        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        var configuredRepository = Assert.Single(repositories) with
        {
            CloneDirectory = clone,
            DevbookFolders = DevbookFolderSetting.Defaults()
        };
        Assert.IsType<Ok>(gitHubSettings.SetRepositories([configuredRepository]).Value);

        var git = new ScriptedGitRepositoryService();

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(store);
        context.Services.AddSingleton<IAppFeatureSettings>(featureSettings);
        context.Services.AddSingleton(gitHubSettings);
        context.Services.AddSingleton<IDevbookFolderSource>(new DevbookFolderSource(gitHubSettings, store));
        context.Services.AddSingleton<ILocalGitRepositoryService>(git);
        context.Services.AddSingleton<InstructionSourceDiscovery>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<DevbookUpdateService>();
        var catalog = new StubBranchCatalog { Branches = branches ?? [], Heads = heads ?? new(StringComparer.Ordinal) };
        catalog.Heads.TryAdd(string.Empty, new GitHubBranchHead("main", "sha-main"));
        context.Services.AddSingleton<IGitHubBranchCatalog>(catalog);
        // Composed as the application composes it: the pane loads the branch
        // overview on opening. Every branch these tests name changes the devbook,
        // so the list they search is the list they listed.
        var comparisons = new ScriptedBranchComparisons();
        foreach (var branch in catalog.Branches)
        {
            comparisons.Changes["sha-" + branch] = [new GitHubChangedFile(".devbook/arc42/adr/0001.md", null, GitHubFileStatus.Modified, "blob")];
        }

        context.Services.AddSingleton<IGitHubBranchComparison>(comparisons);
        context.Services.AddSingleton<DevbookBranchComparisons>();
        context.Services.AddSingleton<DevbookBranchOverview>();
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<DevbookChapterWriter>();

        return new Harness(temp, context, configuredRepository.Alias, git, gitHubSettings, catalog);
    }

    private static void Write(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private sealed record Harness(
        TemporaryDirectory Temp,
        BunitContext Context,
        string RepositoryAlias,
        ScriptedGitRepositoryService Git,
        GitHubSettingsStore Settings,
        StubBranchCatalog Catalog) : IAsyncDisposable
    {
        /// <summary>Renders the pane and waits for the branch overview it starts
        /// on opening to land, so no test races that background re-render.</summary>
        public IRenderedComponent<DevbookPane> Render()
        {
            var component = Context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, RepositoryAlias));
            var overview = Context.Services.GetRequiredService<DevbookBranchOverview>();
            component.WaitForAssertion(() => Assert.NotNull(overview.Current(RepositoryAlias)));
            component.WaitForAssertion(() => Assert.False(overview.IsLoading(RepositoryAlias)));
            return component;
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            Temp.Dispose();
        }
    }
}
