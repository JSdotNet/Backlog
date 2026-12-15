using Backlog.Infrastructure.GitHub;

using Microsoft.Data.Sqlite;
using Backlog.Modules.Devbook.Adapters.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Domain menu with the Behaviour view switched on
/// (<c>.devbook/domain/devbook/context.md#behaviour-view</c>): one Behaviour row per
/// bounded context, in the Features position of the reading order, in place of the
/// Features and Requirements rows and their split children. With the switch off the
/// menu is the one <see cref="DevbookMenuDomainUnitsTests"/> pins.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class DevbookMenuBehaviourRowTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    /// <summary>Backlog's own <c>.devbook/domain/tasks/</c>, unsplit.</summary>
    private static readonly string[] Tasks =
    [
        "context.md", "dependencies.md", "domain.invariants.md", "domain.md", "features.md",
        "flow.md", "model.md", "requirements.md", "scenarios.md"
    ];

    /// <summary>A split context with Actors and Skills beside its features and
    /// requirements, the way Fincent's <c>financieel/</c> splits them.</summary>
    private static readonly string[] Split =
    [
        "context.md", "actors.md", "domain.md", "skills.md", "model.md",
        "features.afspraken.md", "features.bankbestanden.md",
        "requirements.md", "requirements.afspraken.md"
    ];

    [Fact]
    public async Task One_Behaviour_row_replaces_the_Features_and_Requirements_rows_in_reading_order()
    {
        var repo = Repository("financieel", Split);

        var context = await LoadContextAsync(repo, "financieel", behaviourView: true);

        Assert.Equal(["Domain", "Actors", "Behaviour", "Skills", "Model"], context.Children.Select(node => node.Label));
        var behaviour = Assert.Single(context.Children, node => node.Label == "Behaviour");
        Assert.Equal("financieel/@behaviour", behaviour.Path);
        Assert.Equal(DevbookMenuNodeKind.File, behaviour.Kind);
        Assert.Empty(behaviour.Children);
        Assert.Null(behaviour.Count);
        Assert.DoesNotContain(Descendants(context), node => node.Path.Contains("/features", StringComparison.Ordinal)
            || node.Path.Contains("/requirements", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unsplit_context_keeps_every_other_row_as_it_was()
    {
        var repo = Repository("tasks", Tasks);

        var context = await LoadContextAsync(repo, "tasks", behaviourView: true);

        Assert.Equal(
            ["tasks/domain.md", "tasks/@behaviour", "tasks/model.md", "tasks/flow.md", "tasks/scenarios.md"],
            context.Children.Select(node => node.Path));
    }

    [Fact]
    public async Task A_context_with_neither_features_nor_requirements_draws_no_Behaviour_row()
    {
        var repo = Repository("monitoring", ["context.md", "domain.md", "model.md"]);

        var context = await LoadContextAsync(repo, "monitoring", behaviourView: true);

        Assert.Equal(["Domain", "Model"], context.Children.Select(node => node.Label));
    }

    [Fact]
    public async Task Switched_off_the_menu_lists_Features_and_Requirements_as_before()
    {
        var repo = Repository("tasks", Tasks);

        var context = await LoadContextAsync(repo, "tasks", behaviourView: false);

        Assert.Equal(
            ["tasks/domain.md", "tasks/features.md", "tasks/requirements.md", "tasks/model.md", "tasks/flow.md", "tasks/scenarios.md"],
            context.Children.Select(node => node.Path));
    }

    /// <summary>A link followed to a features or requirements file finds no row of its
    /// own while the Behaviour row stands in for both, and lands on that row.</summary>
    [Theory]
    [InlineData("tasks/features.md", "tasks/@behaviour")]
    [InlineData("tasks/requirements.md", "tasks/@behaviour")]
    [InlineData("financieel/features.afspraken.md", "financieel/@behaviour")]
    [InlineData("financieel/requirements.afspraken.md", "financieel/@behaviour")]
    [InlineData("tasks/model.md", "")]
    public void A_features_or_requirements_file_is_shown_on_its_context_s_Behaviour_row(string path, string hosts)
    {
        Assert.Equal(hosts.Split('|', StringSplitOptions.RemoveEmptyEntries), DevbookMenu.DomainUnitHosts(path));
    }

    [Theory]
    [InlineData("tasks/@behaviour", DomainViewPage.Behaviour)]
    [InlineData("financieel/@behaviour", DomainViewPage.Behaviour)]
    [InlineData("tasks/features.md", DomainViewPage.Features)]
    [InlineData("tasks/requirements.md", DomainViewPage.Requirements)]
    [InlineData("tasks", DomainViewPage.Context)]
    public void The_Behaviour_row_opens_the_Behaviour_page(string path, DomainViewPage page)
    {
        Assert.Equal(page, DomainViewUnit.PageFor(path));
    }

    [Fact]
    public void The_Behaviour_page_is_keyed_and_titled()
    {
        Assert.Equal("behaviour", DomainViewUnit.Key(DomainViewPage.Behaviour));
        Assert.Equal("Behaviour", DomainViewUnit.Title(DomainViewPage.Behaviour));
    }

    private static IEnumerable<DevbookMenuNode> Descendants(DevbookMenuNode node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private string Repository(string context, IReadOnlyList<string> files)
    {
        var repo = TempDir();
        var domain = Path.Combine(repo, ".domain");
        var directory = Path.Combine(domain, context);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(domain, "context-map.md"), "# Context map");

        foreach (var file in files) File.WriteAllText(Path.Combine(directory, file), $"# {file}");

        return repo;
    }

    private async Task<DevbookMenuNode> LoadContextAsync(string repo, string context, bool behaviourView)
    {
        var settings = new GitHubSettingsStore(Path.Combine(TempDir(), "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        settings.SetRepositories(repositories);
        settings.SetCloneDirectory("backlog", repo);

        var tree = await new DevbookMenu(new DevbookFolderSource(settings))
            .LoadAsync(["domain"], cancellationToken: TestContext.Current.CancellationToken, behaviourView: behaviourView);

        var root = Assert.Single(tree.Roots);
        Assert.True(root.Available, root.Message);
        return Assert.Single(root.Children, node => node.Key == context);
    }

    private string TempDir()
    {
        var temp = new TemporaryDirectory("devbook-menu-behaviour-row-tests");
        _temps.Add(temp);
        return temp.Path;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        foreach (var temp in _temps) temp.Dispose();
    }
}
