using System.ComponentModel;
using Backlog.Modules.DevPc.UI;
using Backlog.Modules.DevPc.UI.DevPcs;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using static Backlog.Modules.DevPc.UnitTests.DevPcsToolListTests;
using static Backlog.Modules.DevPc.UnitTests.ToolsPaneTests;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The cases of <c>.devbook/domain/dev-pc-management/requirements.md</c> that had no
/// test reaching the screen, one test each and named after its case.
/// <para>
/// The keyboard and the phone width drive the tools pane, and a refused update the
/// Overview, with the port faked. Creating the catalog from this machine and the
/// read-only host's Update all put the screen over the real tools adapter on a temporary folder, because what they
/// promise — which values reach the written file, what the adapter says it left out,
/// what a catalog-only host refuses — is the adapter's half of the answer.
/// </para>
/// </summary>
public sealed class ToolsPaneRequirementCaseTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("tools-pane-requirement-cases");

    private static readonly PcFolder DevPc = new("7d3b1c4e-2f6a-4a8b-9c0d-1e2f3a4b5c6d", "dev-pc");

    public void Dispose() => _temp.Dispose();

    // ------------------------------------------------- The keyboard reaches every control

    /// <summary>The right arrow on the Plugins tab moves the focus, and the selection
    /// with it, to the Marketplaces tab beside it.</summary>
    [Fact]
    public void Along_the_strip()
    {
        // Given the Tools pane with the Plugins tab selected
        using var context = Context(FakeDevToolService.With(Tool("plugin:architecture", "architecture")));
        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-tab-plugins']").Click();
        var focusCalls = FocusCalls(context);

        // When the person presses the right arrow on it
        pane.Find("[data-testid='tools-tab-plugins']").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });

        // Then the Marketplaces tab is selected and focused
        var marketplaces = pane.Find("[data-testid='tools-tab-marketplaces']");
        Assert.Equal("true", marketplaces.GetAttribute("aria-selected"));
        Assert.Equal("0", marketplaces.GetAttribute("tabindex"));
        Assert.Equal("-1", pane.Find("[data-testid='tools-tab-plugins']").GetAttribute("tabindex"));

        // The focus itself is a call into the browser, made once for the move: the
        // roving tabindex above says which tab it lands on.
        Assert.Equal(focusCalls + 1, FocusCalls(context));
    }

    private static int FocusCalls(BunitContext context) =>
        context.JSInterop.Invocations.Count(invocation => invocation.Identifier.EndsWith(".focus", StringComparison.Ordinal));

    // ------------------------------------- The pane does not scroll sideways at phone width

    /// <summary>
    /// The tab strip is a row of its own that scrolls sideways inside the pane, so the
    /// pane itself never has to.
    /// <para>
    /// Read from the pane as it renders and from the stylesheet that lays it out:
    /// bUnit has no box to measure, so the claim is the pairing — the tablist sits in
    /// the strip, and the strip is the element that scrolls, its tabs kept on one line.
    /// </para>
    /// </summary>
    [Fact]
    public void Tab_strip()
    {
        // Given a tools catalog with a plugin
        using var context = Context(FakeDevToolService.With(Tool("plugin:architecture", "architecture")));

        // When the Tools pane renders
        var pane = context.Render<ToolsPane>();

        // Then its tablist sits in a strip that scrolls sideways, its tabs on one line
        var list = pane.Find("[data-testid='tools-tablist']");
        Assert.Contains("tools-tabs__strip", list.ParentElement!.ClassList);
        Assert.Contains("tools-tabs", list.ParentElement!.ParentElement!.ClassList);

        var css = Css();
        var strip = Block(css, ".tools-tabs__strip {");
        Assert.Contains("overflow-x: auto;", strip, StringComparison.Ordinal);
        Assert.Contains("min-width: 0;", strip, StringComparison.Ordinal);
        Assert.Contains("min-width: 0;", Block(css, ".tools-tabs {"), StringComparison.Ordinal);
        Assert.Contains("flex-wrap: nowrap;", Block(css, ".tools-tabs__strip > .tabs__list {"), StringComparison.Ordinal);
    }

    /// <summary>A row whose note is one long registry path draws the note on a line of its
    /// own whose words may break anywhere, so the path breaks inside the card.</summary>
    [Fact]
    public void Long_note()
    {
        // Given a tool whose note is one long registry path
        const string path = @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\{0D2A6B8E-4C1F-4E3A-9B7D-5A2C8F1E6D3B}";
        using var context = Context(FakeDevToolService.With(
            Tool("plugin:architecture", "architecture") with { Status = $"Configured plugin · {path}" }));

        // When the Tools pane renders
        var pane = context.Render<ToolsPane>();

        // Then the note is on a line of its own whose words may break anywhere
        var note = pane.Find("[data-tool-key='plugin:architecture'] [data-testid='tools-row-note']");
        Assert.Equal(path, note.TextContent.Trim());
        Assert.Contains("tools-inventory__note", note.ClassList);

        var rule = Block(Css(), ".tools-inventory__note {");
        Assert.Contains("display: block;", rule, StringComparison.Ordinal);
        Assert.Contains("overflow-wrap: anywhere;", rule, StringComparison.Ordinal);
    }

    // ------------------------------------------------ Each tool action reports its outcome

    /// <summary>An Update the port refuses: the Overview says why, and its last run says it
    /// failed.</summary>
    [Fact]
    public void A_failed_update()
    {
        // Given a tool with an update available, and a port that refuses it
        var service = FakeDevToolService.With(Application("Git.Git", "Git", availableVersion: "1.1.0")) with { Succeeds = false };
        using var context = OverviewContext(service);
        var overview = context.Render<DevPcsOverviewScreen>();

        // When the person clicks its Update
        overview.Find("[data-testid='devpcs-need-app:Git.Git-act']").Click();

        // Then the message says why and the last run says it failed
        overview.WaitForAssertion(() => Assert.Contains(
            "it failed.",
            overview.Find("[data-testid='devpcs-overview-last-run']").TextContent,
            StringComparison.Ordinal));
        Assert.Contains(
            FakeDevToolService.RefusalMessage,
            overview.Find("[data-testid='devpcs-overview-message']").TextContent,
            StringComparison.Ordinal);
    }

    // --------------------------------- A read-only host's Update all is kept as a failed run

    /// <summary>
    /// On the catalog-only host, the one the harness runs, Update all is refused before
    /// a tool is touched: the last run says it failed, it took no tool steps, and the
    /// refusal is its transcript.
    /// </summary>
    [Fact]
    public async Task Read_only_host()
    {
        // Given the Overview on the catalog-only host, Update all enabled
        var tools = CatalogOnly("""{ "plugins": [], "mcpServers": [] }""");
        using var context = OverviewContext(tools);
        var overview = context.Render<DevPcsOverviewScreen>();
        overview.WaitForAssertion(() => Assert.False(overview.Find("[data-testid='devpcs-overview-update-all']").HasAttribute("disabled")));

        // When the person clicks Update all
        overview.Find("[data-testid='devpcs-overview-update-all']").Click();

        // Then the run is kept as Failed, with no tool steps and the refusal as its transcript
        overview.WaitForAssertion(() => Assert.Contains(
            "it failed.",
            overview.Find("[data-testid='devpcs-overview-last-run']").TextContent,
            StringComparison.Ordinal));
        var run = await tools.ReadLastRunAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(run);
        Assert.Equal(DevToolRunKind.UpdateAll, run.Kind);
        Assert.Equal(DevToolRunOutcome.Failed, run.Outcome);
        Assert.Empty(run.Steps);
        Assert.Contains("Tool updates are only available in the desktop app.", run.Transcript, StringComparison.Ordinal);
    }

    // ------------------------------------------- Creating a catalog from this machine

    /// <summary>An MCP server registered with Claude with an Authorization header and an
    /// API key in its environment: created from this machine, the catalog's entry for it
    /// carries neither value.</summary>
    [Fact]
    public async Task A_server_with_a_token()
    {
        // Given an MCP server registered with Claude with an Authorization header and an API key
        var (tools, catalogPath) = OverManifests(
            claudeUserConfig: """
                {
                  "mcpServers": {
                    "search": {
                      "type": "stdio",
                      "command": "search-server",
                      "args": [ "--stdio" ],
                      "headers": { "Authorization": "Bearer sk-live-header-1234" },
                      "env": { "SEARCH_API_KEY": "sk-live-env-5678" }
                    }
                  }
                }
                """);
        using var context = Context(tools);
        var pane = context.Render<ToolsPane>();

        // When the person creates the catalog from this machine
        pane.Find("[data-testid='tools-create-catalog']").Click();

        // Then the catalog names the server and carries neither secret
        // The file is there before it is written in full, so the wait is for its content.
        pane.WaitForAssertion(() => Assert.Contains("search-server", File.ReadAllText(catalogPath), StringComparison.Ordinal));
        var written = await File.ReadAllTextAsync(catalogPath, TestContext.Current.CancellationToken);
        Assert.DoesNotContain("sk-live-header-1234", written, StringComparison.Ordinal);
        Assert.DoesNotContain("sk-live-env-5678", written, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer", written, StringComparison.Ordinal);
    }

    /// <summary>A Claude plugin installed for one project only is left out of the catalog
    /// created from this machine, and the pane says so once the catalog is there.</summary>
    [Fact]
    public void What_was_left_out()
    {
        // Given a Claude plugin installed for the user, and one for one project only
        var (tools, catalogPath) = OverManifests(
            claudeInstalledPlugins: """
                {
                  "version": 2,
                  "plugins": {
                    "architecture@jsdotnet-ai-plugins": [ { "scope": "user", "version": "0.6.0" } ],
                    "finance-only@jsdotnet-ai-plugins": [ { "scope": "project", "projectPath": "D:\\Repos\\finance" } ]
                  }
                }
                """,
            claudeKnownMarketplaces: """
                { "jsdotnet-ai-plugins": { "source": { "source": "github", "repo": "JSdotNet/ai-plugins" } } }
                """);
        using var context = Context(tools);
        var pane = context.Render<ToolsPane>();

        // When the person creates the catalog from this machine
        pane.Find("[data-testid='tools-create-catalog']").Click();

        // Then the pane says one project-only plugin was left out
        pane.WaitForAssertion(() =>
        {
            Assert.True(File.Exists(catalogPath));
            Assert.NotEmpty(pane.FindAll("[data-tool-key]"));
            Assert.Contains(
                "1 Claude plugin installed only for a project",
                pane.Find(".tools-panel__message").TextContent,
                StringComparison.Ordinal);
        });
    }

    // ------------------------------------------------------------ fixtures

    /// <summary>The catalog-only tools adapter over a workspace holding
    /// <paramref name="catalog"/>, as the harness composes it.</summary>
    private DevToolService CatalogOnly(string catalog)
    {
        var root = _temp.Combine("workspace");
        Directory.CreateDirectory(Path.Combine(root, ".tools"));
        File.WriteAllText(Path.Combine(root, ".tools", DevToolConfigurationPaths.CatalogFileName), catalog);

        return DevToolService.CatalogOnly(
            Path.Combine(root, ".tools", DevToolConfigurationPaths.CatalogFileName),
            DevPc,
            _temp.Combine("choices", "this-pc.json"));
    }

    /// <summary>
    /// The desktop head's tools adapter, with no catalog yet, reading the hosts'
    /// manifests from a temporary home rather than the machine the suite runs on.
    /// <para>
    /// Its processes go through <see cref="NoCli"/> for the same reason. Creating the
    /// catalog re-lists it, and the pane renders again only once that listing is
    /// done, which is when bUnit next checks a wait. Over the real runner the listing
    /// asked this machine's own <c>claude</c> and <c>copilot</c>, so a wait for the
    /// written file lasted as long as those CLIs took to answer — past ten seconds on
    /// the CI runner.
    /// </para>
    /// </summary>
    private (DevToolService Tools, string CatalogPath) OverManifests(
        string? claudeUserConfig = null,
        string? claudeInstalledPlugins = null,
        string? claudeKnownMarketplaces = null)
    {
        var home = _temp.Combine("home");
        var manifests = DevToolHostManifestPaths.ForUser(home, Path.Combine(home, "roaming"), Path.Combine(home, "local"));

        if (claudeUserConfig is not null) Write(manifests.ClaudeUserConfig, claudeUserConfig);
        if (claudeInstalledPlugins is not null) Write(manifests.ClaudeInstalledPlugins, claudeInstalledPlugins);
        if (claudeKnownMarketplaces is not null) Write(manifests.ClaudeKnownMarketplaces, claudeKnownMarketplaces);

        var paths = DevToolConfigurationPaths.FromStorageRoot(_temp.Combine("repo"), DevPc);

        var tools = new DevToolService(
            paths.CatalogPath,
            NoCli.Instance,
            DevToolService.DefaultConcurrency,
            claudeDesktopConfigPaths: [Path.Combine(home, "claude-desktop", "claude_desktop_config.json")])
        {
            HostManifestPaths = manifests,
            ClaudeFolder = Path.Combine(home, ".claude"),
            Pc = DevPc
        };

        return (tools, paths.CatalogPath);
    }

    /// <summary>A machine with none of the CLIs a listing asks: every launch fails to
    /// start, which the adapter reads as "not found".</summary>
    private sealed class NoCli : IDevToolProcessRunner
    {
        public static NoCli Instance { get; } = new();

        public Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct) =>
            throw new Win32Exception(2, $"An error occurred trying to start process '{launch.FileName}'.");
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static string Css() => File.ReadAllText(
        RepositoryRoot.File("src", "Modules", "DevPc", "Backlog.Modules.DevPc.UI", "wwwroot", "devpc.css")).Replace("\r\n", "\n");

    private static string Block(string css, string opening)
    {
        var start = css.IndexOf(opening, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{opening} should exist.");

        var end = css.IndexOf('}', start);
        return css[start..(end + 1)];
    }
}
