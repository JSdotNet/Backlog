using System.ComponentModel;
using System.Text.Json;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>A marketplace the list takes from another source than Claude has it from, in Claude's own folder
/// (.devbook/domain/dev-pc-management/requirements.md#requirement-a-moved-marketplace-is-followed-with-its-plugins).</summary>
public sealed class DevToolMovedMarketplaceTests : IDisposable
{
    private const string OldSource = "https://old.invalid/market.git";
    private const string NewSource = "https://new.invalid/market.git";

    private readonly TemporaryDirectory _temp = new("devpcs-moved-marketplace");
    private readonly FakeClaude _claude = new();

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_moved_marketplace_reads_as_an_update_that_names_both_sources()
    {
        var row = await RowAsync();

        Assert.Equal(DevToolState.Update, DevToolStates.Of(row));
        Assert.Contains(OldSource, row.Status, StringComparison.Ordinal);
        Assert.Contains(NewSource, row.Status, StringComparison.Ordinal);
        Assert.Empty(_claude.Changes);
    }

    [Fact]
    public async Task A_moved_marketplace_is_added_again_and_its_plugins_come_back_as_they_were()
    {
        var result = await UpdateAsync();

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(
            [
                "marketplace remove market",
                $"marketplace add {NewSource}",
                "install on@market --scope user",
                "install off@market --scope user",
                "disable off@market"
            ],
            _claude.Changes);
        Assert.Equal(DevToolState.Current, DevToolStates.Of(await RowAsync()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_move_leaves_the_old_sources_copies_behind_unless_a_program_uses_them(bool inUse)
    {
        var copy = _temp.Combine("claude", "plugins", "cache", "market", "on", "1.0.0", "plugin.json");
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        await File.WriteAllTextAsync(copy, "{}", Ct);
        using var program = inUse ? File.Open(copy, FileMode.Open, FileAccess.Read, FileShare.Read) : null;

        var result = await UpdateAsync();

        Assert.True(result.Succeeded, result.Message);
        AssertPluginsAreBack();
        Assert.Equal(inUse ? ["market"] : [], Directory.GetDirectories(_temp.Combine("claude", "plugins", "cache")).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(NewSource)]
    [InlineData("")]
    public async Task A_marketplace_that_did_not_move_is_only_updated(string registered)
    {
        _claude.Marketplaces["market"] = registered;

        var result = await UpdateAsync();

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(["marketplace update market"], _claude.Changes);
        Assert.Equal(DevToolState.Current, DevToolStates.Of(await RowAsync()));
    }

    [Fact]
    public async Task A_moved_marketplace_that_was_not_added_is_added_with_its_plugins_the_next_time()
    {
        _claude.Fails = "marketplace add";

        var failed = await UpdateAsync();

        Assert.False(failed.Succeeded);
        Assert.Contains("market", failed.Message, StringComparison.Ordinal);
        Assert.Equal(DevToolState.Missing, DevToolStates.Of(await RowAsync()));

        _claude.Fails = null;
        var retried = await UpdateAsync();

        Assert.True(retried.Succeeded, retried.Message);
        AssertPluginsAreBack();
        Assert.Equal(DevToolState.Current, DevToolStates.Of(await RowAsync()));
    }

    [Theory]
    [InlineData("install off@market")]
    [InlineData("disable")]
    public async Task A_move_that_stopped_halfway_is_an_update_until_every_plugin_is_as_it_was(string fails)
    {
        _claude.Fails = fails;

        var stopped = await UpdateAsync();

        Assert.False(stopped.Succeeded);
        Assert.Contains($"or delete {_temp.Combine("claude", "plugins", "moved-market.json")} to leave those plugins out", stopped.Message, StringComparison.Ordinal);
        Assert.Equal(DevToolState.Update, DevToolStates.Of(await RowAsync()));

        _claude.Fails = null;
        Assert.True((await UpdateAsync()).Succeeded);

        AssertPluginsAreBack();
        Assert.Equal(DevToolState.Current, DevToolStates.Of(await RowAsync()));
    }

    [Theory]
    [InlineData("ls-remote")]
    [InlineData("list")]
    [InlineData("marketplace remove")]
    public async Task What_cannot_be_followed_yet_leaves_claude_as_it_is(string fails)
    {
        _claude.Fails = fails;

        Assert.False((await UpdateAsync()).Succeeded);

        Assert.Equal(OldSource, _claude.Marketplaces["market"]);
        AssertPluginsAreBack();
    }

    [Fact]
    public async Task A_github_shorthand_is_looked_for_at_its_url()
    {
        await UpdateAsync("Owner/One");

        Assert.Contains("ls-remote https://github.com/Owner/One.git HEAD", _claude.Asked);
        Assert.Contains("marketplace add Owner/One", _claude.Changes);
    }

    private void AssertPluginsAreBack()
    {
        Assert.True(_claude.Plugins["on@market"]);
        Assert.False(_claude.Plugins["off@market"]);
    }

    private async Task<DevToolInfo> RowAsync()
    {
        _claude.Changes.Clear();

        return Assert.Single((await Service(NewSource).ListAsync(Ct)).Tools);
    }

    private Task<DevToolActionResult> UpdateAsync(string source = NewSource) => Service(source).UpdateAsync("marketplace:market", Ct);

    private DevToolService Service(string source)
    {
        var path = DevToolConfigurationPaths.FromStorageRoot(_temp.Path, TestMachine.DevPc).CatalogPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $$"""{ "claude": { "marketplaces": [ { "name": "market", "source": "{{source}}" } ] } }""");

        return new DevToolService(path, _claude, 1, null, [_temp.Combine("none.json")]) { Pc = TestMachine.DevPc, ClaudeFolder = _temp.Combine("claude") };
    }

    /// <summary>A Claude that forgets a marketplace's plugins on remove and refuses to switch off what is off,
    /// beside a git that reaches every source.</summary>
    private sealed class FakeClaude : IDevToolProcessRunner
    {
        public Dictionary<string, string> Marketplaces { get; } = new() { ["market"] = OldSource };

        /// <summary>The user-scope plugins, and whether each is on.</summary>
        public Dictionary<string, bool> Plugins { get; } = new() { ["on@market"] = true, ["off@market"] = false, ["other@elsewhere"] = true };

        /// <summary>What the plugin commands changed, or tried to, in order.</summary>
        public List<string> Changes { get; } = [];

        public List<string> Asked { get; } = [];

        /// <summary>The start of the command that fails.</summary>
        public string? Fails { get; set; }

        public Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct)
        {
            if (launch.FileName is not ("claude.cmd" or "git")) throw new Win32Exception(2, $"No '{launch.FileName}' here.");

            var line = string.Join(' ', launch.Arguments.SkipWhile(argument => argument == "plugin"));
            Asked.Add(line);
            if (launch.FileName == "claude.cmd" && launch.Arguments[0] == "plugin" && !line.EndsWith("--json", StringComparison.Ordinal)) Changes.Add(line);

            return Task.FromResult(Fails is { } fails && line.StartsWith(fails, StringComparison.Ordinal) || !Apply(line, out var output)
                ? new DevToolProcessResult(1, string.Empty, $"{line} failed")
                : new DevToolProcessResult(0, output, string.Empty));
        }

        private bool Apply(string line, out string output)
        {
            output = "ok";
            var words = line.Split(' ');
            switch (words)
            {
                case ["marketplace", "list", ..]:
                    output = JsonSerializer.Serialize(Marketplaces.Select(marketplace => new { name = marketplace.Key, source = "git", url = marketplace.Value }));
                    return true;
                case ["list", ..]:
                    // A project's own install of a plugin the person has switched off is another install.
                    output = JsonSerializer.Serialize(Plugins.Select(plugin => new { id = plugin.Key, scope = "user", enabled = plugin.Value })
                        .Append(new { id = "off@market", scope = "project", enabled = true })
                        .Append(new { id = "project@market", scope = "project", enabled = true }));
                    return true;
                case ["marketplace", "remove", var name]:
                    foreach (var id in Plugins.Keys.Where(id => id.EndsWith($"@{name}", StringComparison.Ordinal)).ToArray()) Plugins.Remove(id);
                    return Marketplaces.Remove(name);
                case ["marketplace", "add", var source]:
                    return Marketplaces.TryAdd("market", source);
                case ["install", var id, ..]:
                    return Plugins.TryAdd(id, true);
                case ["disable", var id]:
                    var wasOn = Plugins.GetValueOrDefault(id);
                    Plugins[id] = false;
                    return wasOn;
                default:
                    return true;
            }
        }
    }
}
