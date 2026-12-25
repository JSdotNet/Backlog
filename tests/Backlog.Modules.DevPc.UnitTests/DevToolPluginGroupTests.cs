using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using static Backlog.Modules.DevPc.UnitTests.ToolsPaneTests;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>The plugins of one repository and its one Update
/// (.devbook/domain/dev-pc-management/requirements.md#requirement-a-repositorys-update-leaves-its-plugins-as-the-list-has-them).</summary>
public sealed class DevToolPluginGroupTests
{
    [Fact]
    public void Plugins_group_by_the_repository_they_come_from_with_its_marketplace()
    {
        var groups = DevToolPluginGroup.Of(
        [
            Marketplace("market-one", "https://github.com/Owner/One.git"),
            Plugin("alpha", DevToolHosts.Claude) with { Source = "Owner/One:plugins/alpha" },
            Plugin("beta", DevToolHosts.Claude) with { Source = "Owner/Two:plugins/beta" },
            Plugin("sourceless", DevToolHosts.Claude) with { Source = null, Marketplace = "market-one" }
        ]);

        Assert.Equal(["Owner/One", "Owner/Two"], groups.Select(group => group.Name));
        Assert.Equal(["market-one"], groups[0].Marketplaces.Select(tool => tool.Name));
        Assert.Equal(["alpha", "sourceless"], groups[0].Plugins.Select(tool => tool.Name));
    }

    [Theory]
    [InlineData(DevToolHosts.Claude, "1.0.0", null, false)]
    [InlineData(DevToolHosts.Claude, "0.9.0", null, true)]
    [InlineData(DevToolHosts.Claude, null, null, true)]
    [InlineData(DevToolHosts.Claude, "1.0.0", "1.0.0", true)]
    [InlineData(DevToolHosts.None, null, null, false)]
    [InlineData(DevToolHosts.None, null, "1.0.0", true)]
    [InlineData(DevToolHosts.None, "1.0.0", null, true)]
    public void An_update_takes_what_is_on_and_behind_or_missing_and_what_is_off_and_installed(DevToolHosts on, string? claude, string? copilot, bool taken) =>
        Assert.Equal(taken, DevToolPluginGroup.InUpdate(Plugin("alpha", on, claude, copilot)));

    [Fact]
    public void A_copy_this_build_cannot_remove_is_no_leftover()
    {
        var plugin = Plugin("alpha", DevToolHosts.None, claude: "1.0.0");

        Assert.Equal(DevToolHosts.Claude, plugin.LeftoverHosts);
        Assert.Equal(DevToolHosts.None, (plugin with { HostStates = [.. plugin.HostStates.Select(state => state with { Removable = false })] }).LeftoverHosts);
        Assert.Equal(DevToolHosts.None, (plugin with { HostStates = [.. plugin.HostStates.Select(state => state with { Runnable = false })] }).LeftoverHosts);
        Assert.False(DevToolPluginGroup.InUpdate(plugin with { HostStates = [.. plugin.HostStates.Select(state => state with { Removable = false })] }));
        Assert.Equal(DevToolHosts.None, (plugin with { ManagedByScript = "script.ps1" }).LeftoverHosts);
    }

    [Fact]
    public async Task An_update_of_a_repository_acts_on_its_own_rows_marketplace_first_and_no_other_repositorys()
    {
        var port = FakeDevToolService.With(
            Plugin("behind", DevToolHosts.Claude, claude: "0.9.0"),
            Plugin("current", DevToolHosts.Claude, claude: "1.0.0"),
            Plugin("leftover", DevToolHosts.None, claude: "1.0.0"),
            Plugin("elsewhere", DevToolHosts.Claude, claude: "0.9.0") with { Source = "Owner/Two:plugins/elsewhere" },
            Marketplace("market-one", "Owner/One") with { Installed = false });

        var result = await UpdateAsync(port, "owner/one");

        Assert.Equal(["marketplace:market-one", "plugin:behind", "plugin:leftover"], port.Updated);
        Assert.True(result.Succeeded);
        Assert.Equal("Updated 2 tool(s), removed 1.", result.Message);
    }

    [Fact]
    public void An_update_switches_on_what_the_host_has_switched_off()
    {
        var plugin = Plugin("alpha", DevToolHosts.Claude, claude: "1.0.0");
        var switchedOff = plugin with { HostStates = [.. plugin.HostStates.Select(state => state with { SwitchedOff = state.Installed })] };

        Assert.True(DevToolPluginGroup.InUpdate(switchedOff));
        Assert.False(DevToolPluginGroup.InUpdate(switchedOff with { ConfiguredEnabled = false, HostStates = [] }));
    }

    [Theory]
    [InlineData("""{ "name": "qa", "marketplace": "", "source": { "repo": "Owner/One", "path": "plugins/qa" } }""", true)]
    [InlineData("""{ "name": "qa", "marketplace": "", "source": { "repo": "owner/Renamed", "path": "plugins/qa" } }""", true)]
    [InlineData("""{ "name": "qa", "marketplace": "", "source": { "repo": "Stranger/One", "path": "plugins/qa" } }""", false)]
    [InlineData("""{ "name": "qa", "marketplace": "", "source": { "repo": "Owner/One", "path": "other/qa" } }""", false)]
    [InlineData("""{ "name": "qa", "marketplace": "market" }""", false)]
    [InlineData("""{ "name": "qa", "marketplace": "" }""", false)]
    [InlineData("""{ "name": "other", "marketplace": "", "source": { "repo": "Owner/One", "path": "plugins/qa" } }""", false)]
    public void Only_a_copilot_plugin_from_the_lists_own_source_is_ours_to_remove(string installed, bool ours) =>
        Assert.Equal(ours, DevToolOutput.IsCopilotPluginFrom($$"""
            // Copilot writes comments here.
            { "installedPlugins": [ {{installed}} ] }
            """, "qa", "Owner/One:plugins/qa"));

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("""{ "installedPlugins": 1 }""")]
    public void A_copilot_config_that_does_not_say_leaves_the_plugin_alone(string? config) =>
        Assert.False(DevToolOutput.IsCopilotPluginFrom(config, "qa", "Owner/One:plugins/qa"));

    [Theory]
    [InlineData(true, false, DevToolState.Current, false)]
    [InlineData(true, true, DevToolState.Update, true)]
    [InlineData(false, true, DevToolState.Missing, true)]
    public void A_moved_marketplace_is_an_update_and_an_unchanged_one_is_not(bool known, bool moved, DevToolState state, bool taken)
    {
        var marketplace = Marketplace("market-one", "Owner/One") with { Installed = known, InstalledVersion = "configured", AvailableVersion = DevToolOutput.NoVersion, MarketplaceMoved = moved };

        Assert.Equal(state, DevToolStates.Of(marketplace));
        Assert.Equal(taken, DevToolPluginGroup.InUpdate(marketplace));
    }

    [Fact]
    public async Task An_update_of_a_repository_that_left_the_list_runs_nothing()
    {
        var port = FakeDevToolService.With(Plugin("behind", DevToolHosts.Claude, claude: "0.9.0"));

        var result = await UpdateAsync(port, "Owner/Gone");

        Assert.False(result.Succeeded);
        Assert.Empty(port.Updated);
    }

    private static async Task<DevToolActionResult> UpdateAsync(IDevToolService port, string repository)
    {
        await using var provider = new ServiceCollection().AddLogging().AddSingleton(port).AddDevPcUseCases().BuildServiceProvider();

        return await provider.GetRequiredService<ICommandHandler<UpdateDevToolPlugins.Command, DevToolActionResult>>()
            .Handle(new UpdateDevToolPlugins.Command(repository), TestContext.Current.CancellationToken);
    }

    /// <summary>A plugin of <c>Owner/One</c> for Claude and Copilot whose newest version is 1.0.0, on for
    /// <paramref name="on"/>; a null version is a host that has not got it.</summary>
    internal static DevToolInfo Plugin(string name, DevToolHosts on, string? claude = null, string? copilot = null) =>
        Tool($"plugin:{name}", name) with
        {
            Source = $"Owner/One:plugins/{name}",
            ConfiguredEnabled = on is not DevToolHosts.None,
            EnabledOn = on is DevToolHosts.None or DevToolHosts.Default ? null : on,
            Hosts = DevToolHosts.Default,
            HostStates = [State(DevToolHosts.Copilot, copilot), State(DevToolHosts.Claude, claude)]
        };

    internal static DevToolInfo Marketplace(string name, string source) =>
        Tool($"marketplace:{name}", name) with { Kind = DevToolKind.Marketplace, Source = source };

    private static DevToolHostState State(DevToolHosts host, string? version) =>
        new(host, version is not null, version ?? DevToolOutput.NotInstalled, "1.0.0", string.Empty);
}
