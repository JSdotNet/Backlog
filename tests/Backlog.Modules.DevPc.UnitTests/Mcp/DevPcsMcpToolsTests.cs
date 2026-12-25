using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

using Backlog.Modules.DevPc.FileSystem;
using Backlog.Modules.DevPc.Mcp;
using Backlog.Modules.DevPc.ToolList;

using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Backlog.Modules.DevPc.UnitTests.Mcp;

/// <summary>
/// The tools Dev PCs' own MCP server serves (local ADR 0103 §6): reading the list and this PC's
/// status, and editing a list entry under the screens' rules — a checkout only, never a secret,
/// never over a list that changed since it was read. None installs or updates anything.
/// </summary>
public sealed class DevPcsMcpToolsTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string List = """
        {
          "format": 2,
          "applications": [
            { "id": "Vendor.Tool", "name": "Tool", "provider": "winget", "enabled": true },
            { "id": "Vendor.Off", "name": "Off", "provider": "winget", "enabled": false }
          ],
          "plugins": [
            { "name": "devbook", "hosts": ["claude"], "enabled": true }
          ],
          "cliTools": [
            { "name": "gh-dash", "npmPackage": "gh-dash", "hosts": ["claude"], "enabled": true }
          ]
        }
        """;

    private static readonly DateTimeOffset Started = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private readonly TemporaryDirectory _temp = new("devpcs-mcp");

    public void Dispose() => _temp.Dispose();

    private DevPcsFolders Folders => new(_temp.Combine("DevPCs"));

    private string ListPath => _temp.Combine("checkout", ".tools", "ai-tools.json");

    [Fact]
    public void The_server_serves_six_tools_and_none_installs_updates_or_runs_a_step()
    {
        var served = typeof(DevPcsMcpTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>()
            .ToList();

        Assert.Equal(["list_entries", "read_status", "read_step_output", "add_entry", "change_entry", "remove_entry"], served);
        Assert.Equal(served, DevPcsMcpTools.Names);
        Assert.DoesNotContain(served, name => name.Contains("install", StringComparison.Ordinal)
            || name.Contains("update", StringComparison.Ordinal)
            || name.Contains("enable", StringComparison.Ordinal)
            || name.Contains("run", StringComparison.Ordinal));
    }

    [Fact]
    public async Task List_entries_answers_each_entry_with_its_state_on_this_pc_and_the_lists_stamp()
    {
        var (tools, service) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);

        var listed = await tools.ListAsync(cancellationToken: Ct);
        var info = (await service.ListAsync(Ct)).Tools.Single(row => row.Key == "app:Vendor.Tool");

        Assert.Equal("checkout", listed.Origin);
        Assert.True(listed.CanEdit);
        Assert.Equal(DevToolConfiguration.StampOf(ListPath), listed.Stamp);

        var tool = Assert.Single(listed.Entries, entry => entry.Key == "app:Vendor.Tool");
        Assert.Equal("application", tool.Kind);
        Assert.Equal("Tool", tool.Name);
        Assert.Equal(DevPcsMcpTools.StateName(DevToolStates.Of(info)), tool.State);
        Assert.Equal(DevToolStates.IsOutstanding(DevToolStates.Of(info)), tool.NeedsAction);

        var off = Assert.Single(listed.Entries, entry => entry.Key == "app:Vendor.Off");
        Assert.Equal("off", off.State);
        Assert.False(off.NeedsAction);
    }

    [Fact]
    public async Task List_entries_narrows_by_kind_and_by_host()
    {
        var (tools, _) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);

        var cli = await tools.ListAsync(kind: "cli-tool", cancellationToken: Ct);
        var claude = await tools.ListAsync(kind: "plugin", host: "claude", cancellationToken: Ct);
        var copilot = await tools.ListAsync(kind: "plugin", host: "copilot", cancellationToken: Ct);

        Assert.Equal(["cli:gh-dash"], cli.Entries.Select(entry => entry.Key));
        Assert.All(claude.Entries, entry => Assert.Contains("claude", entry.Hosts));
        Assert.Contains(claude.Entries, entry => entry.Key == "plugin:devbook");
        Assert.DoesNotContain(copilot.Entries, entry => entry.Key == "plugin:devbook");
        await Assert.ThrowsAsync<McpException>(() => tools.ListAsync(kind: "widget", cancellationToken: Ct));
        await Assert.ThrowsAsync<McpException>(() => tools.ListAsync(host: "vscode", cancellationToken: Ct));
    }

    [Fact]
    public async Task Read_status_counts_the_states_and_names_the_list_and_the_last_run()
    {
        var (tools, service) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);

        var before = await tools.StatusAsync(Ct);
        await service.SaveLastRunAsync(Run(), Ct);
        var after = await tools.StatusAsync(Ct);

        Assert.Equal(Environment.MachineName, before.Pc);
        Assert.Equal("checkout", before.List.Origin);
        Assert.True(before.List.CanEdit);
        Assert.Equal(DevToolConfiguration.StampOf(ListPath), before.List.Stamp);
        Assert.Equal(before.List.Entries, before.States.Values.Sum());
        Assert.True(before.States["off"] >= 1);
        Assert.Null(before.LastRun);

        var run = Assert.IsType<DevPcsRunPayload>(after.LastRun);
        Assert.Equal("update-all", run.Kind);
        Assert.Equal("partly-failed", run.Outcome);
        Assert.Equal(["Tool", "gh-dash"], run.Steps.Select(step => step.Name));
    }

    [Fact]
    public async Task Read_step_output_answers_one_step_and_the_runs_transcript()
    {
        var (tools, service) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);

        var none = await Assert.ThrowsAsync<McpException>(() => tools.StepOutputAsync(cancellationToken: Ct));
        Assert.Contains("No run has finished", none.Message, StringComparison.Ordinal);

        await service.SaveLastRunAsync(Run(), Ct);

        var output = await tools.StepOutputAsync("gh-dash", Ct);
        var whole = await tools.StepOutputAsync(cancellationToken: Ct);

        var step = Assert.IsType<DevPcsStepPayload>(output.Step);
        Assert.Equal("failed", step.Outcome);
        Assert.Contains("npm install -g gh-dash", output.Transcript, StringComparison.Ordinal);
        Assert.Null(whole.Step);
        Assert.Equal(2, whole.Run.Steps.Count);

        var unknown = await Assert.ThrowsAsync<McpException>(() => tools.StepOutputAsync("Nothing", Ct));
        Assert.Contains("Tool, gh-dash", unknown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_entry_is_added_to_a_list_read_from_a_checkout()
    {
        var (tools, _) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);
        var stamp = (await tools.ListAsync(cancellationToken: Ct)).Stamp;

        var added = await tools.AddAsync("application", Entry("""{ "id": "Vendor.New", "name": "New", "provider": "winget", "enabled": true }"""), stamp, Ct);

        Assert.Equal("app:Vendor.New", added.Key);
        Assert.Equal(DevToolConfiguration.StampOf(ListPath), added.Stamp);
        Assert.NotEqual(stamp, added.Stamp);
        Assert.NotNull(DevToolConfiguration.EntryOf(ReadList(), "app:Vendor.New"));
        Assert.Contains((await tools.ListAsync(cancellationToken: Ct)).Entries, entry => entry.Key == "app:Vendor.New");
    }

    [Fact]
    public async Task An_entry_is_changed_in_place_and_keeps_its_neighbours()
    {
        var (tools, _) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);
        var stamp = (await tools.ListAsync(cancellationToken: Ct)).Stamp;

        var changed = await tools.ChangeAsync("app:Vendor.Tool", Entry("""{ "id": "Vendor.Tool", "name": "Tool, renamed", "provider": "winget", "enabled": false }"""), stamp, Ct);

        Assert.Equal("app:Vendor.Tool", changed.Key);
        var applications = (JsonArray)ReadList()["applications"]!;
        Assert.Equal("Tool, renamed", (string?)applications[0]!["name"]);
        Assert.Equal("Vendor.Off", (string?)applications[1]!["id"]);
    }

    [Fact]
    public async Task An_entry_is_removed()
    {
        var (tools, _) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);
        var stamp = (await tools.ListAsync(cancellationToken: Ct)).Stamp;

        await tools.RemoveAsync("cli:gh-dash", stamp, Ct);

        Assert.Null(DevToolConfiguration.EntryOf(ReadList(), "cli:gh-dash"));
        Assert.NotNull(DevToolConfiguration.EntryOf(ReadList(), "app:Vendor.Tool"));
        Assert.False(File.Exists(ListPath + ".bak"));
    }

    /// <summary>As the screens do: a removed row added again is not switched off by a choice nobody remembers.</summary>
    [Fact]
    public async Task Removing_or_renaming_an_entry_takes_this_pcs_own_switch_with_it()
    {
        var (tools, service) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);
        await service.DisableAsync("app:Vendor.Tool", Ct);
        await service.DisableAsync("plugin:devbook", Ct);
        Assert.Contains("Vendor.Tool", File.ReadAllText(Folders.PcConfigPath), StringComparison.Ordinal);

        var stamp = (await tools.ListAsync(cancellationToken: Ct)).Stamp;
        var removed = await tools.RemoveAsync("app:Vendor.Tool", stamp, Ct);
        await tools.ChangeAsync("plugin:devbook", Entry("""{ "name": "devbook-two", "hosts": ["claude"], "enabled": true }"""), removed.Stamp, Ct);

        var choices = File.ReadAllText(Folders.PcConfigPath);
        Assert.DoesNotContain("Vendor.Tool", choices, StringComparison.Ordinal);
        Assert.DoesNotContain("devbook", choices, StringComparison.Ordinal);
    }

    /// <summary>A screen loaded before a hand edit is still refused after a session read the list.</summary>
    [Fact]
    public async Task Reading_over_mcp_leaves_the_screens_write_held_to_what_the_screen_loaded()
    {
        var (tools, service) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);
        await service.ListAsync(Ct);
        var edited = List.Replace("\"Tool\"", "\"Tool, edited by hand\"", StringComparison.Ordinal);
        File.WriteAllText(ListPath, edited);

        await tools.ListAsync(cancellationToken: Ct);
        await tools.StatusAsync(Ct);
        var screen = await service.RemoveAsync("app:Vendor.Off", Ct);

        Assert.False(screen.Succeeded);
        Assert.Equal(edited, File.ReadAllText(ListPath));
    }

    [Theory]
    [InlineData(ToolListOrigin.GitHub, DevPcsToolService.ReadOnlyMessage)]
    [InlineData(ToolListOrigin.OfflineCopy, DevPcsToolService.CopyMessage)]
    public async Task A_list_not_read_from_a_checkout_is_never_edited(ToolListOrigin origin, string message)
    {
        var (tools, _) = await ToolsAsync(origin, canEdit: false);
        var stamp = (await tools.ListAsync(cancellationToken: Ct)).Stamp;

        var add = await Assert.ThrowsAsync<McpException>(() => tools.AddAsync("application", Entry("""{ "id": "Vendor.New", "provider": "winget" }"""), stamp, Ct));
        var change = await Assert.ThrowsAsync<McpException>(() => tools.ChangeAsync("app:Vendor.Tool", Entry("""{ "id": "Vendor.Tool" }"""), stamp, Ct));
        var remove = await Assert.ThrowsAsync<McpException>(() => tools.RemoveAsync("app:Vendor.Tool", stamp, Ct));

        Assert.All([add, change, remove], refusal => Assert.Equal(message, refusal.Message));
        Assert.Equal(List, File.ReadAllText(ListPath));
    }

    [Fact]
    public async Task An_entry_holding_a_secret_is_refused_and_the_list_is_left_as_it_was()
    {
        var (tools, _) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);
        var stamp = (await tools.ListAsync(cancellationToken: Ct)).Stamp;

        var refused = await Assert.ThrowsAsync<McpException>(() => tools.AddAsync(
            "mcp-server",
            Entry("""{ "name": "svc", "type": "http", "url": "https://svc.invalid/mcp", "headers": { "Authorization": "Bearer abcdefghijklmnopqrstuvwxyz0123456789" } }"""),
            stamp,
            Ct));

        Assert.Contains("secret", refused.Message, StringComparison.Ordinal);
        Assert.Equal(List, File.ReadAllText(ListPath));
    }

    [Fact]
    public async Task A_write_stops_when_the_list_changed_since_it_was_read()
    {
        var (tools, _) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);
        var stamp = (await tools.ListAsync(cancellationToken: Ct)).Stamp;

        var edited = List.Replace("\"Tool\"", "\"Tool, edited by hand\"", StringComparison.Ordinal);
        File.WriteAllText(ListPath, edited);

        var stale = await Assert.ThrowsAsync<McpException>(() => tools.RemoveAsync("app:Vendor.Tool", stamp, Ct));
        var missing = await Assert.ThrowsAsync<McpException>(() => tools.RemoveAsync("app:Vendor.Tool", " ", Ct));

        Assert.Equal(DevPcsListEditor.ChangedMessage, stale.Message);
        Assert.Equal(DevPcsListEditor.NoStampMessage, missing.Message);
        Assert.Equal(edited, File.ReadAllText(ListPath));
    }

    /// <summary>As the screens do: .devbook/domain/dev-pc-management/features.md#script-steps.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_plugin_entry_is_read_only_while_the_ai_tools_step_is_on(bool stepOn)
    {
        var step = $$"""{ "id": "ai-tools", "name": "AI tools", "provider": "manual", "enabled": {{(stepOn ? "true" : "false")}}, "script": "{{DevToolSetupStep.AiToolsScript}}" }""";
        var list = List.Replace("\"applications\": [", $"\"applications\": [ {step},", StringComparison.Ordinal);
        var (tools, _) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true, list);
        var stamp = (await tools.ListAsync(cancellationToken: Ct)).Stamp;
        var renamed = Entry("""{ "name": "devbook-two", "hosts": ["claude"], "enabled": true }""");

        if (!stepOn)
        {
            Assert.Equal("plugin:devbook-two", (await tools.ChangeAsync("plugin:devbook", renamed, stamp, Ct)).Key);
            return;
        }

        var change = await Assert.ThrowsAsync<McpException>(() => tools.ChangeAsync("plugin:devbook", renamed, stamp, Ct));
        var remove = await Assert.ThrowsAsync<McpException>(() => tools.RemoveAsync("plugin:devbook", stamp, Ct));

        Assert.All([change, remove], refusal => Assert.Equal(DevPcsToolService.PluginsByScriptMessage, refusal.Message));
        Assert.Equal(list, File.ReadAllText(ListPath));

        await tools.RemoveAsync("cli:gh-dash", stamp, Ct);
        Assert.Null(DevToolConfiguration.EntryOf(ReadList(), "cli:gh-dash"));
    }

    [Fact]
    public async Task An_entry_with_no_id_another_entrys_id_or_an_unknown_key_is_refused()
    {
        var (tools, _) = await ToolsAsync(ToolListOrigin.Checkout, canEdit: true);
        var stamp = (await tools.ListAsync(cancellationToken: Ct)).Stamp;

        var noId = await Assert.ThrowsAsync<McpException>(() => tools.AddAsync("application", Entry("""{ "name": "Nameless" }"""), stamp, Ct));
        var twice = await Assert.ThrowsAsync<McpException>(() => tools.AddAsync("application", Entry("""{ "id": "Vendor.Tool" }"""), stamp, Ct));
        var onto = await Assert.ThrowsAsync<McpException>(() => tools.ChangeAsync("app:Vendor.Tool", Entry("""{ "id": "Vendor.Off" }"""), stamp, Ct));
        var gone = await Assert.ThrowsAsync<McpException>(() => tools.RemoveAsync("app:Vendor.Gone", stamp, Ct));
        var badKey = await Assert.ThrowsAsync<McpException>(() => tools.RemoveAsync("Vendor.Tool", stamp, Ct));
        var notObject = await Assert.ThrowsAsync<McpException>(() => tools.AddAsync("application", Entry("[1]"), stamp, Ct));

        Assert.Contains("id", noId.Message, StringComparison.Ordinal);
        Assert.Contains("already has app:Vendor.Tool", twice.Message, StringComparison.Ordinal);
        Assert.Contains("already has app:Vendor.Off", onto.Message, StringComparison.Ordinal);
        Assert.Contains("Vendor.Gone", gone.Message, StringComparison.Ordinal);
        Assert.Contains("not an entry's key", badKey.Message, StringComparison.Ordinal);
        Assert.Contains("JSON object", notObject.Message, StringComparison.Ordinal);
        Assert.Equal(List, File.ReadAllText(ListPath));
    }

    [Fact]
    public async Task A_checkout_without_a_list_has_nothing_to_edit()
    {
        const string message = "There is no tool list in the checkout yet. You can create one there.";
        using var service = new DevPcsToolService(
            new DevPcsSettingsStore(Folders.SettingsPath),
            new FixedReader(new ToolListReading(ListPath, ToolListOrigin.None, CanEdit: true, ReadAt: null, Entries: 0, message)),
            path => DevToolService.CatalogOnly(path, TestMachine.DevPc, Folders.PcConfigPath));
        var tools = new DevPcsMcpTools(service, service, Folders);

        var listed = await tools.ListAsync(cancellationToken: Ct);
        var status = await tools.StatusAsync(Ct);
        var add = await Assert.ThrowsAsync<McpException>(() => tools.AddAsync("application", Entry("""{ "id": "Vendor.New" }"""), "stamp", Ct));

        Assert.Equal(("none", false, string.Empty, message), (listed.Origin, listed.CanEdit, listed.Stamp, listed.Message));
        Assert.Equal(("none", false, string.Empty), (status.List.Origin, status.List.CanEdit, status.List.Stamp));
        Assert.Equal(message, add.Message);
        Assert.False(File.Exists(ListPath));
    }

    private async Task<(DevPcsMcpTools Tools, DevPcsToolService Service)> ToolsAsync(ToolListOrigin origin, bool canEdit, string list = List)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ListPath)!);
        File.WriteAllText(ListPath, list);

        var service = new DevPcsToolService(
            new DevPcsSettingsStore(Folders.SettingsPath),
            new FixedReader(new ToolListReading(ListPath, origin, canEdit, DateTimeOffset.UnixEpoch, 4, "Found.")),
            path => DevToolService.CatalogOnly(path, TestMachine.DevPc, Folders.PcConfigPath));
        await service.ReloadAsync(Ct);

        return (new DevPcsMcpTools(service, service, Folders), service);
    }

    private JsonObject ReadList() => (JsonObject)JsonNode.Parse(File.ReadAllText(ListPath))!;

    private static JsonElement Entry(string json) => JsonElement.Parse(json);

    private static DevToolLastRun Run() => new(
        DevToolRunKind.UpdateAll,
        Started,
        Started.AddSeconds(30),
        DevToolRunOutcome.PartlyFailed,
        [
            new DevToolRunStep("Tool", "1.0.0", "1.1.0", DevToolRunOutcome.Succeeded, TimeSpan.FromSeconds(10)),
            new DevToolRunStep("gh-dash", null, "4.0.0", DevToolRunOutcome.Failed, TimeSpan.FromSeconds(20))
        ],
        "$ winget upgrade Vendor.Tool\nDone.\n\n$ npm install -g gh-dash\nnpm ERR! offline\nexit code 1\n\nUpdated 1 of 2 tool(s).");

    private sealed class FixedReader(ToolListReading reading) : IToolListReader
    {
        public Task<ToolListReading> ReadAsync(DevPcsSettings settings, CancellationToken ct = default) => Task.FromResult(reading);
    }
}
