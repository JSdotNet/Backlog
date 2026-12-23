using System.Text.Json.Nodes;

using Backlog.Desktop.UI.Extensions;
using Backlog.Desktop.UI.Mcp;
using Backlog.Infrastructure.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Backlog's own registration in a Claude folder, as Settings › MCP server writes it (local ADR
/// 0103): the user-scope <c>backlog</c> server in <c>.claude.json</c> and the question relay's five
/// hooks in <c>settings.json</c>, in this user's folder and in each herdr account folder. Every
/// test writes temp folders; no real Claude folder is touched.
/// </summary>
public sealed class BacklogClaudeRegistrationTests : IDisposable
{
    private const string HeadersHelper = "node \"C:/Users/me/AppData/Local/Backlog/hooks/backlog-mcp-headers.mjs\" g_delivery";

    private static readonly string Script = Path.Combine(Path.GetTempPath(), "AppData", "Local", "Backlog", "hooks", "ask-backlog.mjs");

    private readonly TemporaryDirectory _temp = new("backlog-claude-registration");

    public void Dispose() => _temp.Dispose();

    private static BacklogClaudeEndpoint Endpoint(int port = 5757) =>
        new(BacklogMcpServerRegistration.EndpointUri(port), HeadersHelper, Script);

    /// <summary>A herdr-style account folder under the temp root: its <c>.claude.json</c> and
    /// <c>settings.json</c> side by side, as <c>CLAUDE_CONFIG_DIR</c> lays them out.</summary>
    private BacklogClaudeTarget Folder(string name)
    {
        var folder = _temp.Combine(name);
        return new BacklogClaudeTarget(folder, new ClaudeConfigFiles(Path.Combine(folder, ".claude.json"), Path.Combine(folder, "settings.json")));
    }

    private static JsonObject Read(string path) => (JsonObject)JsonNode.Parse(File.ReadAllText(path))!;

    private static void Write(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }

    [Fact]
    public async Task A_fresh_folder_gets_the_server_and_the_five_hooks()
    {
        var target = Folder("fresh");

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.Registered, outcome.State);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse($$"""{ "type": "http", "url": "http://127.0.0.1:5757/mcp", "headersHelper": {{JsonValue.Create(HeadersHelper).ToJsonString()}} }"""),
            Read(target.Files.UserConfigPath)["mcpServers"]?["backlog"]));
        Assert.False(ClaudeQuestionHooks.Merge(Read(target.Files.UserSettingsPath), Script));
    }

    [Fact]
    public async Task A_rerun_leaves_both_files_byte_for_byte()
    {
        var target = Folder("rerun");
        await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);
        var config = File.ReadAllBytes(target.Files.UserConfigPath);
        var settings = File.ReadAllBytes(target.Files.UserSettingsPath);

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.Registered, outcome.State);
        Assert.Equal(config, File.ReadAllBytes(target.Files.UserConfigPath));
        Assert.Equal(settings, File.ReadAllBytes(target.Files.UserSettingsPath));
    }

    [Fact]
    public async Task A_registration_on_another_port_is_described_as_pointing_elsewhere_and_rewritten()
    {
        var target = Folder("drifted");
        await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(6060), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.PointsElsewhere, (await BacklogClaudeRegistration.DescribeAsync(target, Endpoint(), TestContext.Current.CancellationToken)).State);

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.Registered, outcome.State);
        Assert.Equal("http://127.0.0.1:5757/mcp", Read(target.Files.UserConfigPath)["mcpServers"]?["backlog"]?["url"]?.GetValue<string>());
    }

    [Fact]
    public async Task Unregister_takes_out_exactly_the_server_and_the_hooks_it_added()
    {
        var target = Folder("unregister");
        Write(target.Files.UserConfigPath, """
            { "numStartups": 12, "mcpServers": { "files": { "type": "stdio", "command": "files-mcp" } } }
            """);
        Write(target.Files.UserSettingsPath, """
            { "hooks": { "Stop": [ { "hooks": [ { "type": "command", "command": "say done" } ] } ] } }
            """);
        var configBefore = Read(target.Files.UserConfigPath);
        var settingsBefore = Read(target.Files.UserSettingsPath);
        await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: false, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.NotRegistered, outcome.State);
        Assert.True(JsonNode.DeepEquals(configBefore, Read(target.Files.UserConfigPath)));
        Assert.True(JsonNode.DeepEquals(settingsBefore, Read(target.Files.UserSettingsPath)));
    }

    [Fact]
    public async Task A_project_scope_registration_is_left_alone_and_said_to_be_there()
    {
        var target = Folder("project");
        const string Project = """{ "type": "http", "url": "http://127.0.0.1:7000/mcp" }""";
        Write(target.Files.UserConfigPath, $$"""
            { "projects": { "D:/Repos/Backlog": { "mcpServers": { "backlog": {{Project}} } } } }
            """);

        Assert.Equal(BacklogClaudeState.ProjectScope, (await BacklogClaudeRegistration.DescribeAsync(target, Endpoint(), TestContext.Current.CancellationToken)).State);

        await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);
        await BacklogClaudeRegistration.ApplyAsync(target, register: false, Endpoint(), TestContext.Current.CancellationToken);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(Project), Read(target.Files.UserConfigPath)["projects"]?["D:/Repos/Backlog"]?["mcpServers"]?["backlog"]));
    }

    [Fact]
    public async Task One_folder_that_cannot_be_read_is_reported_and_the_others_are_still_written()
    {
        var broken = Folder("broken");
        var healthy = Folder("healthy");
        Write(broken.Files.UserConfigPath, "{ not json");

        var outcomes = await BacklogClaudeRegistration.ApplyAllAsync([broken, healthy], register: true, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Collection(
            outcomes,
            failed =>
            {
                Assert.Equal(broken, failed.Target);
                Assert.Equal(BacklogClaudeState.Failed, failed.State);
                Assert.Contains(broken.Files.UserConfigPath, failed.Problem, StringComparison.Ordinal);
            },
            written => Assert.Equal((healthy, BacklogClaudeState.Registered), (written.Target, written.State)));
        Assert.Equal("{ not json", File.ReadAllText(broken.Files.UserConfigPath));
        Assert.False(File.Exists(broken.Files.UserSettingsPath));
    }

    /// <summary>The hooks travel with the server: when <c>.claude.json</c> cannot be changed,
    /// neither registering nor unregistering touches <c>settings.json</c>.</summary>
    [Fact]
    public async Task A_folder_whose_server_entry_cannot_be_changed_keeps_its_hooks_as_they_were()
    {
        var target = Folder("half");
        await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);
        var settings = File.ReadAllBytes(target.Files.UserSettingsPath);
        File.WriteAllText(target.Files.UserConfigPath, "{ not json");

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: false, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.Failed, outcome.State);
        Assert.Equal(settings, File.ReadAllBytes(target.Files.UserSettingsPath));
    }

    /// <summary>With no delivery grant there is no headers helper, and a server Claude would
    /// call with no credential is refused on every call: register refuses and writes nothing.</summary>
    [Fact]
    public async Task Without_a_delivery_grant_registering_is_refused_and_writes_nothing()
    {
        var target = Folder("no-grant");

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint() with { HeadersHelper = null }, TestContext.Current.CancellationToken);

        Assert.Equal((BacklogClaudeState.Failed, BacklogClaudeRegistration.NoGrant), (outcome.State, outcome.Problem));
        Assert.False(Directory.Exists(target.Name));
    }

    [Fact]
    public async Task Describe_reads_each_state_and_writes_nothing()
    {
        var target = Folder("describe");

        Assert.Equal(BacklogClaudeState.NotRegistered, (await BacklogClaudeRegistration.DescribeAsync(target, Endpoint(), TestContext.Current.CancellationToken)).State);
        Assert.False(Directory.Exists(target.Name));

        await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);
        Assert.Equal(BacklogClaudeState.Registered, (await BacklogClaudeRegistration.DescribeAsync(target, Endpoint(), TestContext.Current.CancellationToken)).State);

        // The server is right but the hooks name another build's script.
        Assert.Equal(
            BacklogClaudeState.PointsElsewhere,
            (await BacklogClaudeRegistration.DescribeAsync(target, Endpoint() with { QuestionHookScript = Script.Replace("Backlog", "Backlog.Debug", StringComparison.Ordinal) }, TestContext.Current.CancellationToken)).State);

        Write(target.Files.UserConfigPath, "[]");
        var failed = await BacklogClaudeRegistration.DescribeAsync(target, Endpoint(), TestContext.Current.CancellationToken);
        Assert.Equal(BacklogClaudeState.Failed, failed.State);
        Assert.Equal("[]", File.ReadAllText(target.Files.UserConfigPath));
    }

    [Fact]
    public void The_registrar_writes_this_user_first_then_each_herdr_folder_on_the_configured_port()
    {
        var settings = new WorkspaceSettingsStore(_temp.Path, _temp.Combine("settings.json"), _ => null)
        {
            ReadEnvironment = name => name == "HERDR_HOME" ? @"D:\herdr" : null
        };
        Assert.Null(settings.SetMcpServerHerdrAccounts([@"%HERDR_HOME%\work"]));
        var source = new McpServerSettingsPageTests.FakeMcpServer { HeadersHelper = HeadersHelper };
        Assert.Null(source.SetPort(6060));

        var registrar = new BacklogClaudeRegistrar(source, settings, Script);

        Assert.Equal(
            [
                new BacklogClaudeTarget(BacklogClaudeRegistrar.CurrentUserName, ClaudeConfigFiles.ForCurrentUser()),
                new BacklogClaudeTarget(@"%HERDR_HOME%\work", new ClaudeConfigFiles(@"D:\herdr\work\.claude.json", @"D:\herdr\work\settings.json"))
            ],
            registrar.Targets);
        Assert.Equal(new BacklogClaudeEndpoint(new Uri("http://127.0.0.1:6060/mcp"), HeadersHelper, Script), registrar.Endpoint);
    }
}
