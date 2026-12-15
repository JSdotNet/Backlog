using Backlog.Infrastructure.GitHub;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// One button whose label is the whole affordance: it says "Check now" until a
/// check has found the clone behind, and "Pull latest" after. Nothing else on the
/// strip tells the reader which of the two pressing it will do, so the label, the
/// count beside it, and the sentence under it are asserted on the rendered markup
/// rather than on the state behind it.
/// <para>
/// The clone these tests point at is a folder they build, not this repository's
/// own checkout, because the point of a pull is that the folder changes: the fake
/// git writes a file the way a real pull would, and what is asserted is that the
/// pane shows it.
/// </para>
/// </summary>
public sealed class DevbookPaneUpdateTests
{
    private const string PulledFileName = "pulled-after-the-check.instructions.md";

    /// <summary>How the menu labels <see cref="PulledFileName"/>: the tree titles
    /// its nodes rather than printing file names, so this is what the assertion
    /// has to look for.</summary>
    private const string PulledMenuLabel = "Pulled After The Check";

    [Fact]
    public async Task Devbook_read_from_a_clone_offers_to_check_the_version_before_anybody_has_asked()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));
        Assert.Equal("Check now", ActionButton(component).TextContent.Trim());
        Assert.Empty(component.FindAll("[data-testid='devbook-update-behind']"));

        // Alert renders nothing at all for an empty message, so an unasked question
        // costs the pane no line of its own.
        Assert.Empty(component.FindAll("[data-testid='devbook-update-status']"));
    }

    /// <summary>No scope has nothing to be behind, and nothing to read either:
    /// the storage folder is never read as a devbook, so the pane rendered with
    /// no repository has no sections and no update control.</summary>
    [Fact]
    public async Task No_scope_is_offered_no_sections_and_no_version_control_at_all()
    {
        await using var harness = CreateHarness();

        var component = harness.RenderWithoutRepository();

        Assert.Empty(component.FindAll(".devbook-stack__nav-item"));
        Assert.Empty(component.FindAll("[data-testid='devbook-update-action']"));
    }

    [Fact]
    public async Task A_repository_nobody_has_cloned_yet_is_offered_no_version_control_either()
    {
        await using var harness = CreateHarness(cloned: false);

        var component = harness.Render();

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-stack__nav-item")));
        Assert.Empty(component.FindAll("[data-testid='devbook-update-action']"));
    }

    [Fact]
    public async Task A_clone_on_the_latest_version_says_so_and_keeps_offering_the_check()
    {
        await using var harness = CreateHarness();
        harness.Git.NextCheck = Check(LocalGitRepositoryCurrency.UpToDate, behind: 0, "On the latest version of origin/main.");

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));
        ActionButton(component).Click();

        component.WaitForAssertion(() =>
        {
            var status = component.Find("[data-testid='devbook-update-status']");
            Assert.Equal("On the latest version of origin/main.", status.TextContent.Trim());
            Assert.Contains("devbook-stack__update-status--ok", status.GetAttribute("class"));
            Assert.Equal("Check now", ActionButton(component).TextContent.Trim());
        });

        Assert.Empty(component.FindAll("[data-testid='devbook-update-behind']"));
    }

    [Fact]
    public async Task A_clone_the_remote_has_moved_past_shows_how_far_behind_and_turns_the_button_into_a_pull()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));
        RemoteMovesAfterTheLoad(component, harness, Check(LocalGitRepositoryCurrency.Behind, behind: 3, "3 commits behind origin/main."));
        ActionButton(component).Click();

        component.WaitForAssertion(() =>
        {
            Assert.Equal("3 behind", component.Find("[data-testid='devbook-update-behind']").TextContent.Trim());
            Assert.Equal("Pull latest", ActionButton(component).TextContent.Trim());

            var status = component.Find("[data-testid='devbook-update-status']");
            Assert.Equal("Local devbook is 3 commits behind origin/main — pull needed.", status.TextContent.Trim());
            Assert.Contains("devbook-stack__update-status--behind", status.GetAttribute("class"));
        });
    }

    [Fact]
    public async Task Pressing_the_button_a_second_time_pulls_and_the_pane_shows_what_arrived()
    {
        await using var harness = CreateHarness();
        harness.Git.NextPull = LocalGitRepositoryPullResult.Succeeded(
            "Pulled the latest JSdotNet/Backlog into the clone.",
            Check(LocalGitRepositoryCurrency.UpToDate, behind: 0, "On the latest version of origin/main."));
        harness.Git.OnPull = harness.WritePulledInstruction;

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));
        Assert.DoesNotContain(PulledMenuLabel, MenuText(component), StringComparison.Ordinal);
        RemoteMovesAfterTheLoad(component, harness, Check(LocalGitRepositoryCurrency.Behind, behind: 1, "1 commit behind origin/main."));

        ActionButton(component).Click();
        component.WaitForAssertion(() => Assert.Equal("Pull latest", ActionButton(component).TextContent.Trim()));

        ActionButton(component).Click();

        component.WaitForAssertion(() =>
        {
            Assert.Equal(1, harness.Git.PullsRequested);
            Assert.Equal(
                "Pulled the latest JSdotNet/Backlog into the clone.",
                component.Find("[data-testid='devbook-update-status']").TextContent.Trim());

            // Back to offering a check, and the count gone: what was behind is not
            // behind any more, so a badge saying otherwise would outlive its fact.
            Assert.Equal("Check now", ActionButton(component).TextContent.Trim());
            Assert.Empty(component.FindAll("[data-testid='devbook-update-behind']"));

            // The point of the whole feature: the menu is built from the folder the
            // pull replaced, so what the pull brought in is on screen. The guard
            // that makes the menu cheap on every parameter set is the same guard
            // that would have left this stale.
            Assert.Contains(PulledMenuLabel, MenuText(component), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task A_refused_pull_says_why_and_leaves_the_button_offering_a_check()
    {
        await using var harness = CreateHarness();
        harness.Git.NextPull = LocalGitRepositoryPullResult.Failed(
            "There are local changes in the clone. Commit or discard them before pulling the latest version.");

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));
        RemoteMovesAfterTheLoad(component, harness, Check(LocalGitRepositoryCurrency.Behind, behind: 2, "2 commits behind origin/main."));

        ActionButton(component).Click();
        component.WaitForAssertion(() => Assert.Equal("Pull latest", ActionButton(component).TextContent.Trim()));

        ActionButton(component).Click();

        component.WaitForAssertion(() =>
        {
            var status = component.Find("[data-testid='devbook-update-status']");
            Assert.Contains("Commit or discard them", status.TextContent, StringComparison.Ordinal);
            Assert.Contains("devbook-stack__update-status--blocked", status.GetAttribute("class"));
            Assert.Equal("Check now", ActionButton(component).TextContent.Trim());
        });

        Assert.Empty(component.FindAll("[data-testid='devbook-update-behind']"));
    }

    [Fact]
    public async Task A_clone_that_cannot_be_pulled_says_why_and_never_offers_to_try()
    {
        await using var harness = CreateHarness();
        harness.Git.NextCheck = Check(
            LocalGitRepositoryCurrency.Diverged,
            behind: 1,
            "This clone has diverged from origin/main: 2 commits here that the remote does not have, and 1 the other way. Resolve it in git.");

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));
        ActionButton(component).Click();

        component.WaitForAssertion(() =>
        {
            var status = component.Find("[data-testid='devbook-update-status']");
            // Behind is behind, diverged or not: a pull is needed, and git's
            // reason says what has to be resolved first.
            Assert.Contains("Pull needed", status.TextContent, StringComparison.Ordinal);
            Assert.Contains("diverged", status.TextContent, StringComparison.Ordinal);
            Assert.Contains("devbook-stack__update-status--behind", status.GetAttribute("class"));
            Assert.Equal("Check now", ActionButton(component).TextContent.Trim());
        });

        Assert.Empty(component.FindAll("[data-testid='devbook-update-behind']"));
        Assert.Equal(0, harness.Git.PullsRequested);
    }

    [Fact]
    public async Task The_version_control_renders_the_librarys_button_rather_than_a_bare_one()
    {
        await using var harness = CreateHarness();

        var component = harness.Render();

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item")));

        // AppButton with Variant.None wearing the pane's own class: a real button
        // element with a type, so the strip keeps the library's keyboard and focus
        // behaviour instead of a hand-rolled copy of it.
        var button = ActionButton(component);
        Assert.Equal("BUTTON", button.TagName);
        Assert.Equal("button", button.GetAttribute("type"));
        Assert.Equal("devbook-stack__update-toggle", button.GetAttribute("class"));
    }

    private static LocalGitRepositoryUpdateCheck Check(LocalGitRepositoryCurrency currency, int behind, string summary) =>
        new(currency, currency is LocalGitRepositoryCurrency.Diverged ? 2 : 0, behind, false, "origin/main", summary);

    private static AngleSharp.Dom.IElement ActionButton(IRenderedComponent<DevbookPane> component) =>
        component.Find("[data-testid='devbook-update-action']");

    private static string MenuText(IRenderedComponent<DevbookPane> component) =>
        string.Join(" ", component.FindAll(".devbook-menu__item").Select(item => item.TextContent));

    /// <summary>
    /// Lets the branch overview's look at the clone land first — it finds the
    /// clone current, and leaves the button offering a check — and only then moves
    /// the remote, so the press after this is a check that finds the move. Without
    /// this, the load itself would find the clone behind and arm the pull before
    /// anybody pressed anything (which <c>DevbookPaneBranchOverviewTests</c> covers).
    /// </summary>
    private static void RemoteMovesAfterTheLoad(IRenderedComponent<DevbookPane> component, Harness harness, LocalGitRepositoryUpdateCheck next)
    {
        component.WaitForAssertion(() =>
        {
            Assert.Equal(1, harness.Git.ChecksRequested);
            Assert.Equal("Check now", ActionButton(component).TextContent.Trim());
        });

        harness.Git.NextCheck = next;
    }

    private static Harness CreateHarness(bool cloned = true)
    {
        var temp = new TemporaryDirectory("backlog-devbook-pane-update-tests");
        var root = temp.Path;
        var clone = Path.Combine(root, "clone");
        WriteDevbookFolders(clone);

        var store = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHubSettings = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var featureSettings = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));


        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        var configuredRepository = Assert.Single(repositories) with
        {
            CloneDirectory = cloned ? clone : null,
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
        // The pane publishes its open chapter here for the Ask AI source; a pane
        // rendered without it would fail on inject, as the application hosts would.
        context.Services.AddScoped<DevbookOpenChapter>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        // Composed as the application composes it: the pane loads the branch
        // overview on opening, and that load looks at the clone once.
        context.Services.AddSingleton<IGitHubBranchComparison>(new ScriptedBranchComparisons());
        context.Services.AddSingleton<DevbookBranchComparisons>();
        context.Services.AddSingleton<DevbookBranchOverview>();
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        // The pane renders a panel, and a panel renders the shared editing
        // surface, which writes. Composing the pane means composing the writer.
        context.Services.AddSingleton<DevbookChapterWriter>();

        return new Harness(temp, clone, context, configuredRepository.Alias, git);
    }

    /// <summary>
    /// Enough of a devbook for every section to resolve and for the
    /// instructions tree — the section the pane opens on — to have something in it.
    /// </summary>
    private static void WriteDevbookFolders(string clone)
    {
        Write(clone, ".github/instructions/already-here.instructions.md", "---\napplyTo: \"**\"\n---\n\n# Already here\n");
        Write(clone, ".domain/context-map.md", "# Context map\n");
        Write(clone, ".arc42/01-introduction-and-goals.md", "# Introduction\n");
        Write(clone, ".tech/technology-graph.md", "# Technology graph\n");
        Write(clone, ".design/README.md", "# Design\n");
    }

    private static void Write(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private sealed record Harness(
        TemporaryDirectory Temp,
        string CloneDirectory,
        BunitContext Context,
        string RepositoryAlias,
        ScriptedGitRepositoryService Git) : IAsyncDisposable
    {
        public IRenderedComponent<DevbookPane> Render() =>
            Context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, RepositoryAlias));

        public IRenderedComponent<DevbookPane> RenderWithoutRepository() =>
            Context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, null));

        /// <summary>What the fake pull leaves behind, standing in for a chapter
        /// somebody else wrote and pushed.</summary>
        public void WritePulledInstruction() =>
            Write(CloneDirectory, $".github/instructions/{PulledFileName}", "---\napplyTo: \"**\"\n---\n\n# Pulled\n");

        /// <summary>Awaited for the reason <c>DevbookPaneOpenErrorTests</c>
        /// spells out: the editing surface the pane renders writes its last pending
        /// save on the way out, and the folder delete must not race it.</summary>
        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            Temp.Dispose();
        }
    }
}
