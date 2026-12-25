using Backlog.Infrastructure.Copilot;
using Backlog.Infrastructure.GitHub;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The legend under the Devbook tree that says what each scenario dot means. It is
/// drawn where a dot can be — a repository whose domain folder has a scenario page
/// — and nowhere else, so a repository without one, and a Brain, carry no key to
/// marks they never show.
/// </summary>
public sealed class DevbookPaneScenarioLegendTests : IDisposable
{
    private const string ScenarioPage = """
        # Scenarios

        ## Place an order

        ```meta
        type: scenario
        ```

        ### The cart is filled
        - **Given** an empty cart
        """;

    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task A_repository_with_a_scenario_page_shows_the_four_dots_under_the_tree()
    {
        await using var harness = CreateHarness(withScenarioPage: true);

        var component = harness.Render();

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='devbook-scenario-legend']")));
        var legend = component.Find("[data-testid='devbook-scenario-legend']");
        Assert.Equal(
            [("passed", "Passed"), ("failed", "Failed"), ("stale", "Stale"), ("never-run", "Never run")],
            legend.QuerySelectorAll("[data-testid='devbook-scenario-legend-item']")
                .Select(item => (item.QuerySelector(".devbook-scenario-dot")!.GetAttribute("data-state"), item.TextContent.Trim())));

        // Each dot is the tree's own shape, hidden from a screen reader: the word
        // beside it already names the state, and saying it twice is noise.
        Assert.All(legend.QuerySelectorAll(".devbook-scenario-dot"), dot =>
        {
            Assert.Equal("true", dot.GetAttribute("aria-hidden"));
            Assert.Null(dot.GetAttribute("role"));
            Assert.Null(dot.GetAttribute("aria-label"));
        });
    }

    [Fact]
    public async Task A_repository_without_a_scenario_page_shows_no_legend()
    {
        await using var harness = CreateHarness(withScenarioPage: false);

        var component = harness.Render();

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".devbook-menu__item--file")));
        Assert.Empty(component.FindAll("[data-testid='devbook-scenario-legend']"));
    }

    /// <summary>The menu is drawn before the scenarios are in, and two repositories
    /// can have a scenarios file at the same path — so the dots of the repository
    /// just left must not be on the one switched to.</summary>
    [Fact]
    public async Task Switching_repository_drops_the_scenarios_of_the_one_left_while_its_own_are_read()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var harness = CreateHarness(withScenarioPage: true, otherScenarios: held.Task);

        var component = harness.Render();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='devbook-scenario-legend']")));

        component.Render(parameters => parameters.Add(pane => pane.RepositoryAlias, harness.OtherRepositoryAlias));

        // The other repository's own menu, its scenarios still being read.
        component.WaitForAssertion(() => Assert.Contains("Billing", component.Find(".devbook-menu").TextContent, StringComparison.Ordinal));
        Assert.Empty(component.FindAll("[data-testid='devbook-scenario-legend']"));

        held.SetResult();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='devbook-scenario-legend']")));
    }

    /// <param name="otherScenarios">When given, a second repository is configured, with
    /// a scenarios file at the same path, whose catalog is held until this completes.</param>
    private Harness CreateHarness(bool withScenarioPage, Task? otherScenarios = null)
    {
        var temp = new TemporaryDirectory("backlog-devbook-pane-legend");
        _temps.Add(temp);
        var root = temp.Path;
        Directory.CreateDirectory(Path.Combine(root, ".domain", "orders"));
        File.WriteAllText(Path.Combine(root, ".domain", "context-map.md"), "# Context Map\n\n```meta\nstatus: draft\n```\n\nThe contexts.\n");
        if (withScenarioPage) File.WriteAllText(Path.Combine(root, ".domain", "orders", "scenarios.md"), ScenarioPage);

        var settings = new WorkspaceSettingsStore(Path.Combine(root, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(root, "github", "github.json"));
        var features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(root, "features", "features.json"));

        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);

        // The domain folder alone: the legend belongs to it, and the test is not also
        // a test of which folders this machine happens to have.
        List<DevbookFolderSetting> folders = [.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = folder.Key is ".domain" })];
        var repository = repositories[0] with { CloneDirectory = root, DevbookFolders = folders };
        GitHubRepositoryRef? other = null;
        if (otherScenarios is not null)
        {
            var otherRoot = Path.Combine(root, "other");
            Directory.CreateDirectory(Path.Combine(otherRoot, ".domain", "orders"));
            Directory.CreateDirectory(Path.Combine(otherRoot, ".domain", "billing"));
            File.WriteAllText(Path.Combine(otherRoot, ".domain", "orders", "scenarios.md"), ScenarioPage);
            File.WriteAllText(Path.Combine(otherRoot, ".domain", "billing", "context.md"), "# Billing\n");
            other = GitHubSettings.ParseText("JSdotNet/Other").Repositories[0] with { CloneDirectory = otherRoot, DevbookFolders = folders };
        }

        Assert.IsType<Ok>(gitHub.SetRepositories(other is null ? [repository] : [repository, other]).Value);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var source = new DevbookFolderSource(gitHub, settings);
        context.Services.AddSingleton(settings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IAppFeatureSettings>(features);
        context.Services.AddSingleton<IDevbookFolderSource>(source);
        context.Services.AddSingleton(new DevbookScenarioStore(
            otherScenarios is null ? source : new HeldContentSource(source, other!.Alias, otherScenarios)));
        context.Services.AddSingleton(sp => new DomainDevbookStore(sp.GetRequiredService<IDevbookFolderSource>()));
        context.Services.AddSingleton<Arc42DevbookStore>();
        context.Services.AddSingleton(new DevbookCopilotCli(new UnavailableCopilotCliLauncher()));
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<DevbookMenu>();
        context.Services.AddSingleton<DevbookScope>();
        context.Services.AddSingleton<ILocalGitRepositoryService, LocalGitRepositoryService>();
        context.Services.AddSingleton<DevbookUpdateService>();
        context.Services.AddSingleton<IGitHubBranchCatalog>(new StubBranchCatalog());
        context.Services.AddSingleton<DevbookSourceSelection>();
        context.Services.AddSingleton<IFolderEditorLauncher, UnsupportedFolderEditorLauncher>();
        context.Services.AddSingleton<DevbookFolderOpenService>();
        context.Services.AddSingleton<IDevbookFolderFinder, DevbookFolderFinder>();
        context.Services.AddSingleton<IGitFileHistoryService>(new StubGitFileHistory());

        return new Harness(context, repository.Alias) { OtherRepositoryAlias = other?.Alias };
    }

    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }

    private sealed record Harness(BunitContext Context, string RepositoryAlias) : IAsyncDisposable
    {
        public string? OtherRepositoryAlias { get; init; }

        public IRenderedComponent<DevbookPane> Render() =>
            Context.Render<DevbookPane>(parameters => parameters.Add(pane => pane.RepositoryAlias, RepositoryAlias));

        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }

    /// <summary>The folder source as the scenario store sees it, with one
    /// repository's content held until <paramref name="release"/> completes.</summary>
    // Differs from StubFolderSource: wraps another source and holds one repository's content.
    private sealed class HeldContentSource(IDevbookFolderSource inner, string heldAlias, Task release) : IDevbookFolderSource
    {
        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public void NotifyContentChanged() => inner.NotifyContentChanged();

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => inner.Folders(repositoryAlias);

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) => inner.Resolve(key, repositoryAlias);

        public async Task<DevbookFolderLocation> PrepareContentAsync(
            string key,
            string? repositoryAlias = null,
            IReadOnlyCollection<string>? relativePaths = null,
            CancellationToken cancellationToken = default)
        {
            if (string.Equals(repositoryAlias, heldAlias, StringComparison.Ordinal)) await release.WaitAsync(cancellationToken);
            return await inner.PrepareContentAsync(key, repositoryAlias, relativePaths, cancellationToken);
        }

        public IDevbookFileTree FileTree(DevbookFolderLocation location) => inner.FileTree(location);
    }
}
