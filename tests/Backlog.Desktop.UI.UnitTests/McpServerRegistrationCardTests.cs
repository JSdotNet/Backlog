using System.Text.Json.Nodes;

using Backlog.Channel.Mcp;
using Backlog.Infrastructure.FileSystem;
using Backlog.SharedKernel.Mcp;

using Bunit;

using Microsoft.Extensions.DependencyInjection;

using static Backlog.Desktop.UI.UnitTests.McpServerSettingsPageTests;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The MCP server page's Claude registration card (local ADR 0103): each Claude folder's state,
/// Register and Unregister over all of them, and the herdr account folders list. The writer is
/// the real one over temp folders; this user's own Claude files are never touched.
/// </summary>
public sealed class McpServerRegistrationCardTests : IDisposable
{
    private const string Helper = "node \"C:/Users/me/AppData/Local/Backlog/hooks/backlog-mcp-headers.mjs\" g_delivery";

    private static readonly string Script = Path.Combine(Path.GetTempPath(), "AppData", "Local", "Backlog", "hooks", "ask-backlog.mjs");

    private readonly TemporaryDirectory _temp = new("mcp-registration-card");

    public void Dispose() => _temp.Dispose();

    private ClaudeConfigFiles UserFiles => new(_temp.Combine("user", ".claude.json"), _temp.Combine("user", ".claude", "settings.json"));

    private string HerdrFolder => _temp.Combine("herdr", "work");

    private WorkspaceSettingsStore Settings() =>
        new(_temp.Combine("app"), _temp.Combine("app", "settings.json"), _ => null);

    private BunitContext Card(FakeMcpServer server, WorkspaceSettingsStore settings, string? script = null)
    {
        var context = Context(server);
        context.Services.AddSingleton(settings);
        context.Services.AddSingleton<IBacklogClaudeRegistrar>(new BacklogClaudeRegistrar(server, settings, script ?? Script, UserFiles));
        return context;
    }

    private static string[] States(IRenderedComponent<McpServerSettingsPage> page) =>
        Column(page, "mcp-server-registration-state");

    [Fact]
    public async Task Each_folder_shows_its_state_this_user_first()
    {
        var settings = Settings();
        Assert.Null(settings.SetMcpServerHerdrAccounts([HerdrFolder]));
        var server = new FakeMcpServer { IsListening = true, HeadersHelper = Helper };
        await BacklogClaudeRegistration.ApplyAsync(
            new BacklogClaudeTarget(BacklogClaudeRegistrar.CurrentUserName, UserFiles),
            register: true,
            new BacklogClaudeRegistrar(server, settings, Script, UserFiles).Endpoint,
            TestContext.Current.CancellationToken);
        using var context = Card(server, settings);

        var page = context.Render<McpServerSettingsPage>();

        page.WaitForAssertion(() => Assert.Equal([BacklogClaudeRegistrar.CurrentUserName, HerdrFolder], Column(page, "mcp-server-registration-folder")));
        Assert.Equal(["Registered", "Not registered"], States(page));
    }

    [Fact]
    public void Register_writes_every_folder_and_shows_what_each_was_left_in()
    {
        var settings = Settings();
        Assert.Null(settings.SetMcpServerHerdrAccounts([HerdrFolder]));
        using var context = Card(new FakeMcpServer { IsListening = true, HeadersHelper = Helper }, settings);
        var page = context.Render<McpServerSettingsPage>();
        page.WaitForAssertion(() => Assert.Equal(["Not registered", "Not registered"], States(page)));

        page.Find("[data-testid='mcp-server-register']").Click();

        page.WaitForAssertion(() => Assert.Equal(["Registered", "Registered"], States(page)));
        Assert.Equal("http://127.0.0.1:5757/mcp", JsonNode.Parse(File.ReadAllText(Path.Combine(HerdrFolder, ".claude.json")))?["mcpServers"]?["backlog"]?["url"]?.GetValue<string>());
    }

    [Fact]
    public void Without_a_delivery_grant_register_says_why_and_writes_nothing()
    {
        using var context = Card(new FakeMcpServer { IsListening = true }, Settings());
        var page = context.Render<McpServerSettingsPage>();

        page.Find("[data-testid='mcp-server-register']").Click();

        page.WaitForAssertion(() => Assert.Equal([BacklogClaudeRegistration.NoGrant], Column(page, "mcp-server-registration-problem")));
        Assert.False(File.Exists(UserFiles.UserConfigPath));
    }

    [Fact]
    public void A_moved_port_shows_as_pointing_elsewhere_and_rewrites_nothing()
    {
        var server = new FakeMcpServer { IsListening = true, HeadersHelper = Helper };
        using var context = Card(server, Settings());
        var page = context.Render<McpServerSettingsPage>();
        page.Find("[data-testid='mcp-server-register']").Click();
        page.WaitForAssertion(() => Assert.Equal(["Registered"], States(page)));
        var written = File.ReadAllText(UserFiles.UserConfigPath);

        Assert.Null(server.SetPort(6060));

        page.WaitForAssertion(() => Assert.Equal(["Points elsewhere"], States(page)));
        Assert.Equal(written, File.ReadAllText(UserFiles.UserConfigPath));
    }

    /// <summary>Committed when the field is left, as every typed setting on these pages is; the
    /// page draws no Save button.</summary>
    [Fact]
    public void Herdr_folders_are_saved_one_per_line_when_the_field_is_left_and_listed()
    {
        var settings = Settings();
        using var context = Card(new FakeMcpServer { IsListening = true, HeadersHelper = Helper }, settings);
        var page = context.Render<McpServerSettingsPage>();
        var field = page.Find("[data-testid='mcp-server-herdr-folders'] textarea");

        field.Input($"{HerdrFolder}\n\n  ");
        Assert.Empty(settings.McpServerHerdrAccounts);
        page.Find("[data-testid='mcp-server-herdr-folders'] textarea").Blur();

        Assert.Equal([HerdrFolder], settings.McpServerHerdrAccounts);
        Assert.Empty(page.FindAll("[data-testid='mcp-server-herdr-save']"));
        page.WaitForAssertion(() => Assert.Equal([BacklogClaudeRegistrar.CurrentUserName, HerdrFolder], Column(page, "mcp-server-registration-folder")));
        Assert.Equal("Saved.", Text(page, "mcp-server-herdr-status"));
    }

    /// <summary>Whatever the writer throws is said on the card; the page stays up and the rows
    /// are read again.</summary>
    [Fact]
    public void A_register_that_throws_is_said_on_the_card_and_the_page_stays_up()
    {
        // A script path that is not fully qualified makes the hooks half throw, past the files.
        using var context = Card(new FakeMcpServer { IsListening = true, HeadersHelper = Helper }, Settings(), script: "hooks/ask-backlog.mjs");
        var page = context.Render<McpServerSettingsPage>();

        page.Find("[data-testid='mcp-server-register']").Click();

        page.WaitForAssertion(() => Assert.StartsWith("Backlog could not be registered: ", Text(page, "mcp-server-registration-error"), StringComparison.Ordinal));
        Assert.Single(States(page));
        Assert.NotNull(page.Find("[data-testid='mcp-server-register']"));
    }

    [Fact]
    public void A_host_with_no_writer_says_registration_is_the_desktop_apps()
    {
        using var context = Context(new FakeMcpServer { IsListening = true });

        var page = context.Render<McpServerSettingsPage>();

        Assert.Equal("Backlog registers itself with Claude from the desktop app.", Text(page, "mcp-server-registration-note"));
        Assert.Empty(page.FindAll("[data-testid='mcp-server-register']"));
    }
}
