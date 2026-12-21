using System.Text.Json.Nodes;

using Backlog.Modules.DevPc.Adapters.Mcp;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.Mcp;

/// <summary>
/// Dev PCs' Settings registers its MCP server in Claude's user settings and takes it out again
/// (local ADR 0103 §6): the user-scope <c>dev-pcs</c> entry alone, with a headers script in place of
/// the token, and every other entry of the file left as it was.
/// </summary>
public sealed class DevPcsClaudeRegistrationTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly Uri Endpoint = DevPcsMcpServerRegistration.EndpointUri(5758);

    private readonly TemporaryDirectory _temp = new("devpcs-claude");

    public void Dispose() => _temp.Dispose();

    private DevPcsFolders Folders => new(_temp.Combine("DevPCs"));

    private string ConfigPath => _temp.Combine("home", ".claude.json");

    private DevPcsClaudeRegistration Registration(Uri? endpoint = null) => new(Folders, ConfigPath, () => endpoint ?? Endpoint);

    [Fact]
    public async Task Registering_writes_the_user_scope_entry_without_the_token_and_keeps_the_rest()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, """{ "numStartups": 3, "mcpServers": { "backlog": { "type": "http", "url": "http://localhost:5757/mcp" } } }""");

        var outcome = await Registration().RegisterAsync(Ct);

        Assert.Equal(DevPcsClaudeState.Registered, outcome.State);

        var root = JsonNode.Parse(File.ReadAllText(ConfigPath))!;
        Assert.Equal(3, (int)root["numStartups"]!);
        Assert.Equal("http://localhost:5757/mcp", (string?)root["mcpServers"]!["backlog"]!["url"]);

        var server = root["mcpServers"]![DevPcsClaudeRegistration.ServerName]!;
        Assert.Equal("http", (string?)server["type"]);
        Assert.Equal("http://localhost:5758/mcp", (string?)server["url"]);
        Assert.Equal($"node \"{Folders.McpHeadersScriptPath.Replace('\\', '/')}\"", (string?)server["headersHelper"]);

        var token = File.ReadAllText(Folders.McpTokenPath);
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.DoesNotContain(token, File.ReadAllText(ConfigPath), StringComparison.Ordinal);
        Assert.Equal(DevPcsClaudeRegistration.HeadersScript, File.ReadAllText(Folders.McpHeadersScriptPath));
    }

    [Fact]
    public async Task Removing_takes_the_entry_out_and_nothing_else()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, """{ "mcpServers": { "backlog": { "type": "http", "url": "http://localhost:5757/mcp" } } }""");
        await Registration().RegisterAsync(Ct);

        var outcome = await Registration().RemoveAsync(Ct);

        Assert.Equal(DevPcsClaudeState.NotRegistered, outcome.State);
        var servers = JsonNode.Parse(File.ReadAllText(ConfigPath))!["mcpServers"]!.AsObject();
        Assert.False(servers.ContainsKey(DevPcsClaudeRegistration.ServerName));
        Assert.True(servers.ContainsKey("backlog"));
    }

    [Fact]
    public async Task Removing_from_a_machine_with_no_claude_settings_writes_none()
    {
        var outcome = await Registration().RemoveAsync(Ct);

        Assert.Equal(DevPcsClaudeState.NotRegistered, outcome.State);
        Assert.False(File.Exists(ConfigPath));
    }

    [Fact]
    public async Task An_entry_for_another_port_reads_as_pointing_elsewhere_until_registered_again()
    {
        await Registration(DevPcsMcpServerRegistration.EndpointUri(6000)).RegisterAsync(Ct);

        var before = await Registration().DescribeAsync(Ct);
        var after = await Registration().RegisterAsync(Ct);

        Assert.Equal(DevPcsClaudeState.PointsElsewhere, before.State);
        Assert.Equal(DevPcsClaudeState.Registered, after.State);
    }

    [Fact]
    public async Task A_settings_file_that_is_not_json_is_left_as_it_was()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, "{ not json");

        var outcome = await Registration().RegisterAsync(Ct);

        Assert.Equal(DevPcsClaudeState.Failed, outcome.State);
        Assert.Equal("{ not json", File.ReadAllText(ConfigPath));
    }

    [Fact]
    public async Task A_registration_whose_token_is_gone_does_not_read_as_registered()
    {
        await Registration().RegisterAsync(Ct);
        File.Delete(Folders.McpTokenPath);

        Assert.Equal(DevPcsClaudeState.PointsElsewhere, (await Registration().DescribeAsync(Ct)).State);
    }

    [Fact]
    public void The_token_is_made_once_and_kept()
    {
        var first = DevPcsMcpToken.GetOrCreate(Folders);
        var second = DevPcsMcpToken.GetOrCreate(Folders);

        Assert.Equal(first, second);
        Assert.True(first.Length >= 43);
    }
}
