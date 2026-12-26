using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.Modules.Work.Contracts;
using Backlog.UI.Components.Icons;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Which tabs other contexts supply to the Devbook for a repository
/// (<see cref="DevbookScope.SuppliedTabs"/>): the one answer the pane's strip and the
/// shell's header option both read (local ADR 0094 §23).
/// </summary>
public sealed class DevbookScopeSuppliedTabsTests : IDisposable
{
    private const string Alias = "backlog";

    private readonly TemporaryDirectory _temp = new("backlog-devbook-scope-supplied-tabs-tests");
    private readonly AppFeatureSettingsStore _features;

    public DevbookScopeSuppliedTabsTests() =>
        _features = new AppFeatureSettingsStore(AppFeatures.All, Path.Combine(_temp.Path, "features.json"));

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Supplied_tabs_come_in_their_own_order()
    {
        var scope = Scope(Tab("second", order: 20), Tab("first", order: 10));

        Assert.Equal(["first", "second"], scope.SuppliedTabs(Alias).Select(tab => tab.Id));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void A_supplied_tab_is_offered_while_its_flag_is_on(bool on, int offered)
    {
        _ = _features.SetEnabled(DevbookFeatures.LobesAtlas, on);

        Assert.Equal(offered, Scope(Tab("extra", feature: DevbookFeatures.LobesAtlas)).SuppliedTabs(Alias).Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("brain")]
    [InlineData("not-configured")]
    public void No_tab_is_supplied_where_no_configured_repository_is_named(string? alias) =>
        Assert.Empty(Scope(Tab("extra")).SuppliedTabs(alias));

    /// <summary>A repository with a supplied tab and no folder has nothing the atlas or
    /// the search could read, so it is no devbook repository to them.</summary>
    [Fact]
    public void A_supplied_tab_is_no_area_of_the_repository()
    {
        var scope = Scope([.. DevbookFolderSetting.Defaults().Select(folder => folder with { Enabled = false })], Tab("extra"));

        Assert.Empty(scope.VisibleAreas(Alias));
        Assert.Empty(scope.DevbookRepositoryAliases());
        Assert.Single(scope.SuppliedTabs(Alias));
    }

    [Theory]
    [InlineData("domain")]
    [InlineData("quality")]
    [InlineData("extra")]
    public void A_tab_id_already_taken_is_refused(string id)
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Scope(Tab("extra"), Tab(id)));

        Assert.Contains($"'{id}'", refused.Message, StringComparison.Ordinal);
    }

    private static DevbookSuppliedTab Tab(string id, int order = 10, string? feature = null) =>
        new(id, id, order, typeof(ActivityIcon), typeof(ActivityIcon), feature);

    private DevbookScope Scope(params DevbookSuppliedTab[] supplied) => Scope(DevbookFolderSetting.Defaults(), supplied);

    private DevbookScope Scope(List<DevbookFolderSetting> folders, params DevbookSuppliedTab[] supplied)
    {
        var repositories = new GitHubSettingsStore(Path.Combine(_temp.Path, "github.json"));
        var (parsed, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        var repository = Assert.Single(parsed) with { DevbookFolders = folders };
        Assert.IsType<Ok>(repositories.SetRepositories([repository]).Value);
        Assert.NotNull(repositories.Current.Find(Alias));

        return new DevbookScope(
            repositories,
            new DevbookFolderSource(repositories, new WorkspaceSettingsStore(Path.Combine(_temp.Path, "store"))),
            _features,
            supplied);
    }
}
