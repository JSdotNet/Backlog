using System.Text.Json.Nodes;

using Backlog.Channel.Mcp;
using Backlog.Infrastructure.FileSystem;
using Backlog.SharedKernel.Mcp;

namespace Backlog.Channel.Mcp.UnitTests;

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
        new(McpEndpoint.Uri(port), HeadersHelper, Script);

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

    private string SharedSettings(string json)
    {
        var shared = _temp.Combine("shared", "settings.json");
        Write(shared, json);
        return shared;
    }

    private static void Link(string link, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        DirectoryLinks.CreateFileLinkOrSkip(link, target);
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

    /// <summary>herdr accounts may share one <c>settings.json</c> through a link: the file it leads
    /// to is written, so every account that shares it still follows it.</summary>
    [Fact]
    public async Task Registering_through_a_linked_settings_file_writes_its_target_and_keeps_the_link()
    {
        var target = Folder("linked");
        var shared = SharedSettings("""{ "model": "shared-model" }""");
        Link(target.Files.UserSettingsPath, shared);

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.Registered, outcome.State);
        Assert.Equal(shared, new FileInfo(target.Files.UserSettingsPath).LinkTarget);
        Assert.Equal("shared-model", Read(shared)["model"]?.GetValue<string>());
        Assert.False(ClaudeQuestionHooks.Merge(Read(shared), Script));
    }

    [Fact]
    public async Task Unregistering_through_a_linked_settings_file_writes_its_target_and_keeps_the_link()
    {
        var target = Folder("linked");
        var shared = SharedSettings("""{ "model": "shared-model" }""");
        await ClaudeQuestionHooks.ApplyAsync(shared, install: true, Script, TestContext.Current.CancellationToken);
        Link(target.Files.UserSettingsPath, shared);

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: false, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.NotRegistered, outcome.State);
        Assert.Equal(shared, new FileInfo(target.Files.UserSettingsPath).LinkTarget);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "model": "shared-model" }"""), Read(shared)));
    }

    [Fact]
    public async Task Registering_through_a_link_whose_target_is_missing_creates_the_target()
    {
        var target = Folder("linked");
        var shared = _temp.Combine("shared", "settings.json");
        Link(target.Files.UserSettingsPath, shared);

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal((BacklogClaudeState.Registered, null), (outcome.State, outcome.Problem));
        Assert.Equal(shared, new FileInfo(target.Files.UserSettingsPath).LinkTarget);
        Assert.False(ClaudeQuestionHooks.Merge(Read(shared), Script));
    }

    [Fact]
    public async Task Registering_through_two_links_to_a_missing_target_creates_the_target_and_keeps_both_links()
    {
        var target = Folder("linked");
        var shared = _temp.Combine("shared", "settings.json");
        var between = _temp.Combine("between", "settings.json");
        Link(between, shared);
        Link(target.Files.UserSettingsPath, between);

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.Registered, outcome.State);
        Assert.Equal(between, new FileInfo(target.Files.UserSettingsPath).LinkTarget);
        Assert.Equal(shared, new FileInfo(between).LinkTarget);
        Assert.False(ClaudeQuestionHooks.Merge(Read(shared), Script));
    }

    /// <summary>Through this machine's own administrative share, or skipped where it has none.</summary>
    [Fact]
    public async Task Registering_through_a_link_to_a_network_share_writes_the_file_on_the_share()
    {
        var target = Folder("linked");
        var shared = SharedSettings("""{ "model": "shared-model" }""");
        var onShare = $@"\\localhost\{shared[0]}${shared[2..]}";
        if (!OperatingSystem.IsWindows() || !File.Exists(onShare)) Assert.Skip("This machine does not serve its drive as a network share.");
        Link(target.Files.UserSettingsPath, onShare);

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: true, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.Registered, outcome.State);
        Assert.Equal(onShare, new FileInfo(target.Files.UserSettingsPath).LinkTarget);
        Assert.Equal("shared-model", Read(shared)["model"]?.GetValue<string>());
        Assert.False(ClaudeQuestionHooks.Merge(Read(shared), Script));
    }

    [Fact]
    public async Task Unregistering_through_a_link_to_a_share_that_cannot_be_reached_is_reported()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("Only Windows reads this path as a network share.");
        var target = Folder("linked");
        Link(target.Files.UserSettingsPath, $@"\\localhost\no-such-share-{Guid.NewGuid():N}\settings.json");

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: false, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.Failed, outcome.State);
        Assert.Contains(target.Files.UserSettingsPath, outcome.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unregistering_through_a_link_to_a_drive_that_is_not_connected_is_reported()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("Only Windows has drive letters.");
        var free = "ZYXWVUTSRQPONMLKJIHGFED".Where(letter => !Directory.Exists($@"{letter}:\")).Take(1).ToList();
        if (free.Count == 0) Assert.Skip("Every drive letter is in use.");
        var target = Folder("linked");
        Link(target.Files.UserSettingsPath, $@"{free[0]}:\shared\settings.json");

        var outcome = await BacklogClaudeRegistration.ApplyAsync(target, register: false, Endpoint(), TestContext.Current.CancellationToken);

        Assert.Equal(BacklogClaudeState.Failed, outcome.State);
        Assert.Contains(target.Files.UserSettingsPath, outcome.Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"UNC\server\share\settings.json", @"\\server\share\settings.json")]
    [InlineData(@"\\server\share\settings.json", @"\\server\share\settings.json")]
    [InlineData(@"C:\shared\settings.json", @"C:\shared\settings.json")]
    [InlineData(@"C:\UNC\settings.json", @"C:\UNC\settings.json")]
    public void A_final_link_target_on_a_network_share_reads_as_the_share_path(string answered, string expected) =>
        Assert.Equal(expected, ClaudeJsonFile.WithShareRoot(answered));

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
                Assert.Equal(broken.Name, failed.Folder);
                Assert.Equal(BacklogClaudeState.Failed, failed.State);
                Assert.Contains(broken.Files.UserConfigPath, failed.Problem, StringComparison.Ordinal);
            },
            written => Assert.Equal((healthy.Name, BacklogClaudeState.Registered), (written.Folder, written.State)));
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
        var source = new FakeMcpServer { HeadersHelper = HeadersHelper };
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
