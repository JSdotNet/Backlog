using System.ComponentModel;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The maintained tool list's format read through the whole listing: a list whose rows name the
/// hosts they are on for loads, and says which host each row is on for.
/// </summary>
public sealed class DevToolListFormatTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-tool-format-tests");

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DevToolService ServiceFor(string catalog)
    {
        var paths = DevToolConfigurationPaths.FromStorageRoot(_temp.Path, TestMachine.DevPc);
        Directory.CreateDirectory(Path.GetDirectoryName(paths.CatalogPath)!);
        File.WriteAllText(paths.CatalogPath, catalog);

        return new DevToolService(paths.CatalogPath, new NothingInstalled(), concurrency: 1) { Pc = TestMachine.DevPc, ClaudeFolder = _temp.Combine("claude") };
    }

    /// <summary>The reported defect: <c>enabled</c> as a list of hosts took the whole listing down.</summary>
    [Fact]
    public async Task A_list_whose_enabled_names_hosts_loads()
    {
        var service = ServiceFor("""
            {
              "plugins": [
                { "name": "alpha", "source": "Owner/Alpha", "hosts": ["claude", "herdr"], "enabled": ["claude"] },
                { "name": "beta", "source": "Owner/Beta", "enabled": true }
              ]
            }
            """);

        var catalog = await service.ListAsync(Ct);

        var alpha = Assert.Single(catalog.Tools, tool => tool.Name == "alpha");
        Assert.True(alpha.ConfiguredEnabled);
        Assert.Equal(DevToolHosts.Claude | DevToolHosts.Herdr, alpha.Hosts);
        Assert.Equal(DevToolHosts.Claude, alpha.EnabledHosts);
        Assert.Equal(DevToolHosts.Default, Assert.Single(catalog.Tools, tool => tool.Name == "beta").EnabledHosts);
    }

    [Fact]
    public async Task A_list_saved_with_a_byte_order_mark_loads()
    {
        var service = ServiceFor("\uFEFF" + """{ "plugins": [ { "name": "alpha", "source": "Owner/Alpha", "enabled": true } ] }""");

        Assert.Single((await service.ListAsync(Ct)).Tools, tool => tool.Name == "alpha");
    }

    [Fact]
    public async Task A_list_newer_than_this_app_is_refused_naming_both_numbers()
    {
        var service = ServiceFor("""{ "format": 99, "plugins": [] }""");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ListAsync(Ct));

        Assert.Contains("99", refused.Message, StringComparison.Ordinal);
        Assert.Contains(DevToolListFormat.Current.ToString(System.Globalization.CultureInfo.InvariantCulture), refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_line_tools_are_rows_of_their_own()
    {
        var service = ServiceFor("""
            {
              "cliTools": [
                { "name": "tool-one", "npmPackage": "@owner/tool-one", "enabled": true, "needs": ["app:OpenJS.NodeJS.LTS"] },
                { "name": "tool-two", "dotnetTool": "Owner.Tool", "enabled": false }
              ]
            }
            """);

        var catalog = await service.ListAsync(Ct);

        var one = Assert.Single(catalog.Tools, tool => tool.Key == DevToolConfiguration.KeyFor(DevToolKind.CliTool, "tool-one"));
        Assert.Equal("@owner/tool-one", one.Source);
        Assert.True(one.ConfiguredEnabled);
        Assert.True(one.Installable);
        Assert.Equal(["app:OpenJS.NodeJS.LTS"], one.Setup!.Needs);
        Assert.False(Assert.Single(catalog.Tools, tool => tool.Name == "tool-two").ConfiguredEnabled);
    }

    /// <summary>herdr is read from the account folders this PC names, and a list that names some is not believed.</summary>
    [Fact]
    public async Task A_herdr_row_reads_the_account_folders_of_this_pc_and_never_those_of_the_list()
    {
        var listAccount = _temp.Combine("list-account");
        var pcAccount = _temp.Combine("pc-account");
        WriteInstalled(listAccount, "alpha@market");
        WriteInstalled(pcAccount, "beta@market");

        var service = ServiceFor($$"""
            {
              "claude": { "marketplaces": [ { "name": "market", "source": "Owner/Market" } ] },
              "herdr": { "accounts": [ {{System.Text.Json.JsonSerializer.Serialize(listAccount)}} ] },
              "plugins": [
                { "name": "alpha", "source": "Owner/Alpha", "hosts": ["herdr"], "enabled": true },
                { "name": "beta", "source": "Owner/Beta", "hosts": ["herdr"], "enabled": true }
              ]
            }
            """);

        var before = await service.ListAsync(Ct);
        Assert.All(before.Tools.Where(tool => tool.Kind is DevToolKind.Plugin), tool => Assert.Empty(tool.HostStates));
        Assert.All(before.Tools.Where(tool => tool.Kind is DevToolKind.Plugin), tool => Assert.Contains("herdr", tool.Status, StringComparison.Ordinal));

        var paths = DevToolConfigurationPaths.FromStorageRoot(_temp.Path, TestMachine.DevPc);
        await DevToolConfiguration.WriteHerdrAccountsAsync(paths, [pcAccount], Ct);

        var after = await service.ListAsync(Ct);

        var alpha = Assert.Single(Assert.Single(after.Tools, tool => tool.Name == "alpha").HostStates);
        var beta = Assert.Single(Assert.Single(after.Tools, tool => tool.Name == "beta").HostStates);
        Assert.Equal(DevToolHosts.Herdr, alpha.Host);
        Assert.False(alpha.Installed);
        Assert.True(beta.Installed);
        Assert.False(beta.Runnable);
    }

    [Fact]
    public async Task A_write_stops_when_the_list_changed_since_it_was_loaded()
    {
        var service = ServiceFor("""{ "plugins": [ { "name": "alpha", "source": "Owner/Alpha", "enabled": true } ] }""");
        await service.ListAsync(Ct);

        var path = DevToolConfigurationPaths.FromStorageRoot(_temp.Path, TestMachine.DevPc).CatalogPath;
        var changed = """{ "plugins": [ { "name": "gamma", "source": "Owner/Gamma", "enabled": true } ] }""";
        File.WriteAllText(path, changed);

        var result = await service.AddAsync(new DevToolDraft(DevToolKind.Plugin, "delta", "Owner/Delta"), Ct);

        Assert.False(result.Succeeded);
        Assert.Contains("changed since", result.Message, StringComparison.Ordinal);
        Assert.Equal(changed, File.ReadAllText(path));

        await service.ListAsync(Ct);
        Assert.True((await service.AddAsync(new DevToolDraft(DevToolKind.Plugin, "delta", "Owner/Delta"), Ct)).Succeeded);
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-a-write-stops-when-the-list-changed-since-it-was-read</remarks>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_import_stops_when_a_list_appeared_since_none_was_found(bool catalogOnly)
    {
        var (service, path) = WithoutList(catalogOnly);
        await service.ListAsync(Ct);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        const string appeared = """{ "plugins": [ { "name": "gamma", "source": "Owner/Gamma", "enabled": true } ] }""";
        File.WriteAllText(path, appeared);

        var result = await service.ImportAsync("""{ "plugins": [] }""", Ct);

        Assert.False(result.Succeeded);
        Assert.Contains("changed since", result.Message, StringComparison.Ordinal);
        Assert.Equal(appeared, File.ReadAllText(path));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task A_list_made_where_none_was_found_takes_the_next_edit(bool catalogOnly, bool fromThisPc)
    {
        var (service, _) = WithoutList(catalogOnly);
        await service.ListAsync(Ct);

        var created = fromThisPc ? await service.CreateCatalogFromMachineAsync(Ct) : await service.CreateCatalogAsync(Ct);
        var added = await service.AddAsync(new DevToolDraft(DevToolKind.Plugin, "delta", "Owner/Delta"), Ct);
        var removed = await service.RemoveAsync("plugin:delta", Ct);

        Assert.All([created, added, removed], result => Assert.True(result.Succeeded, result.Message));
    }

    private (DevToolService Service, string Path) WithoutList(bool catalogOnly)
    {
        var paths = DevToolConfigurationPaths.FromStorageRoot(_temp.Path, TestMachine.DevPc);
        var path = paths.CatalogPath;
        var home = _temp.Combine("home");

        return (catalogOnly
            ? DevToolService.CatalogOnly(path, TestMachine.DevPc, paths.PcConfigPath)
            : new DevToolService(path, new NoProcessRunner(), DevToolService.DefaultConcurrency, claudeDesktopConfigPaths: [])
            {
                Pc = TestMachine.DevPc,
                ClaudeFolder = Path.Combine(home, ".claude"),
                HostManifestPaths = DevToolHostManifestPaths.ForUser(home, Path.Combine(home, "roaming"), Path.Combine(home, "local"))
            }, path);
    }

    [Fact]
    public async Task A_list_holding_a_secret_is_not_read()
    {
        var service = ServiceFor("""
            {
              "mcpServers": [
                { "name": "remote", "type": "http", "url": "https://example.test/mcp", "headers": { "Authorization": "Bearer abc123" }, "enabled": true }
              ]
            }
            """);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ListAsync(Ct));

        Assert.Contains("mcpServers[1].headers.Authorization", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("abc123", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_row_on_only_for_a_host_it_is_not_for_offers_nothing_to_install()
    {
        var service = ServiceFor("""
            { "plugins": [ { "name": "alpha", "source": "Owner/Alpha", "hosts": ["copilot"], "enabled": ["herdr"] } ] }
            """);

        var alpha = Assert.Single((await service.ListAsync(Ct)).Tools, tool => tool.Name == "alpha");

        Assert.Equal(DevToolHosts.None, alpha.EnabledHosts);
        Assert.False(alpha.CanInstall);
    }

    [Fact]
    public async Task A_list_whose_script_climbs_out_of_its_folder_is_not_read()
    {
        var service = ServiceFor("""
            { "plugins": [ { "name": "alpha", "source": "Owner/Alpha", "enabled": true, "script": "../escape.ps1" } ] }
            """);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ListAsync(Ct));

        Assert.Contains("alpha", refused.Message, StringComparison.Ordinal);
        Assert.Contains("../escape.ps1", refused.Message, StringComparison.Ordinal);
    }

    private static void WriteInstalled(string account, string pluginId)
    {
        Directory.CreateDirectory(Path.Combine(account, "plugins"));
        File.WriteAllText(
            Path.Combine(account, "plugins", "installed_plugins.json"),
            $$"""{ "version": 2, "plugins": { "{{pluginId}}": [ { "scope": "user", "version": "1.0.0" } ] } }""");
    }

    /// <summary>A machine with none of the CLIs a listing asks: every launch fails to start.</summary>
    private sealed class NothingInstalled : IDevToolProcessRunner
    {
        public Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct) =>
            throw new Win32Exception(2, $"An error occurred trying to start process '{launch.FileName}'.");
    }
}
