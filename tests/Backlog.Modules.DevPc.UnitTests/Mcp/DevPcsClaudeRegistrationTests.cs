using System.Text.Json.Nodes;

using Backlog.Modules.DevPc.Mcp;

namespace Backlog.Modules.DevPc.UnitTests.Mcp;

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
    public async Task A_server_list_that_is_no_json_object_is_left_as_it_was()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, """{ "mcpServers": [] }""");

        var outcome = await Registration().RegisterAsync(Ct);

        Assert.Equal(DevPcsClaudeState.Failed, outcome.State);
        Assert.Equal($"{ConfigPath}: \"mcpServers\" is not a JSON object. It was left as it was.", outcome.Message);
        Assert.Equal("""{ "mcpServers": [] }""", File.ReadAllText(ConfigPath));
    }

    /// <summary>Accounts may share one settings file through a link: the file it leads to is written, so
    /// every account that shares it still follows it.</summary>
    [Fact]
    public async Task Registering_through_a_linked_settings_file_writes_its_target_and_keeps_the_link()
    {
        var shared = SharedConfig("""{ "numStartups": 3 }""");
        Link(shared);

        var outcome = await Registration().RegisterAsync(Ct);

        Assert.Equal(DevPcsClaudeState.Registered, outcome.State);
        Assert.Equal(shared, new FileInfo(ConfigPath).LinkTarget);
        var root = JsonNode.Parse(File.ReadAllText(shared))!;
        Assert.Equal(3, (int)root["numStartups"]!);
        Assert.NotNull(root["mcpServers"]![DevPcsClaudeRegistration.ServerName]);
    }

    [Fact]
    public async Task Removing_through_a_linked_settings_file_writes_its_target_and_keeps_the_link()
    {
        var shared = SharedConfig("""{ "numStartups": 3, "mcpServers": { "dev-pcs": { "type": "http" } } }""");
        Link(shared);

        var outcome = await Registration().RemoveAsync(Ct);

        Assert.Equal(DevPcsClaudeState.NotRegistered, outcome.State);
        Assert.Equal(shared, new FileInfo(ConfigPath).LinkTarget);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "numStartups": 3 }"""), JsonNode.Parse(File.ReadAllText(shared))));
    }

    [Fact]
    public async Task Registering_through_a_link_whose_target_is_missing_creates_the_target()
    {
        var shared = _temp.Combine("shared", ".claude.json");
        Link(shared);

        var outcome = await Registration().RegisterAsync(Ct);

        Assert.Equal(DevPcsClaudeState.Registered, outcome.State);
        Assert.Equal(shared, new FileInfo(ConfigPath).LinkTarget);
        Assert.NotNull(JsonNode.Parse(File.ReadAllText(shared))!["mcpServers"]![DevPcsClaudeRegistration.ServerName]);
    }

    [Theory]
    [InlineData("describe")]
    [InlineData("register")]
    [InlineData("remove")]
    public async Task A_link_to_a_share_that_cannot_be_reached_is_a_failure_and_stays(string action)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows reads this path as a network share.");

        await FailsAndKeepsTheLinkAsync(action, $@"\\localhost\no-such-share-{Guid.NewGuid():N}\.claude.json");
    }

    [Theory]
    [InlineData("describe")]
    [InlineData("register")]
    [InlineData("remove")]
    public async Task A_link_to_a_drive_that_is_not_connected_is_a_failure_and_stays(string action)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has drive letters.");
        var free = "ZYXWVUTSRQPONMLKJIHGFED".Where(letter => !Directory.Exists($@"{letter}:\")).Take(1).ToList();
        Assert.SkipWhen(free.Count == 0, "Every drive letter is in use.");

        await FailsAndKeepsTheLinkAsync(action, $@"{free[0]}:\shared\.claude.json");
    }

    private async Task FailsAndKeepsTheLinkAsync(string action, string target)
    {
        Link(target);
        var registration = Registration();

        var outcome = await (action switch
        {
            "describe" => registration.DescribeAsync(Ct),
            "register" => registration.RegisterAsync(Ct),
            _ => registration.RemoveAsync(Ct)
        });

        Assert.Equal(DevPcsClaudeState.Failed, outcome.State);
        Assert.StartsWith($"{ConfigPath} could not be read", outcome.Message, StringComparison.Ordinal);
        Assert.Equal(target, new FileInfo(ConfigPath).LinkTarget);
        Assert.Equal([ConfigPath], Directory.GetFileSystemEntries(Path.GetDirectoryName(ConfigPath)!));
    }

    private string SharedConfig(string content)
    {
        var shared = _temp.Combine("shared", ".claude.json");
        Directory.CreateDirectory(Path.GetDirectoryName(shared)!);
        File.WriteAllText(shared, content);
        return shared;
    }

    /// <summary>Makes Claude's settings file a link to <paramref name="target"/>, or skips where this PC makes none.</summary>
    private void Link(string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        DirectoryLinks.CreateFileLinkOrSkip(ConfigPath, target);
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
