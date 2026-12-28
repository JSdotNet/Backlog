using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The half of the application providers that can be checked without a machine to
/// check it on: how a declared command is launched, what arguments the package
/// managers are handed, which array a key routes to, and what a write to the
/// Claude desktop app's own config leaves behind.
///
/// <para>The process launching itself has no seam and is deliberately not mocked
/// — the same call this class makes about the parsers. What is here instead is
/// every fact that a mocked process would have agreed with just as happily as the
/// real one: that <c>--silent</c> is not <c>-s</c>, that <c>code</c> is not an
/// executable, that <c>flags</c> is 402, and that a settings file must come back
/// with the settings still in it.</para>
/// </summary>
public class DevToolApplicationTests
{
    // ---------------------------------------------------------------- launching

    /// <summary><c>code</c> resolves to <c>bin\code.cmd</c>, and a redirected
    /// launch cannot use the shell — so starting it directly throws before there
    /// is any output to explain why.</summary>
    [Fact]
    public void A_shell_command_is_launched_through_cmd_rather_than_directly()
    {
        var spec = DevToolCommands.VsCodeExtensionList();

        Assert.Equal("cmd.exe", spec.FileName);
        Assert.Equal(["/c", "code", "--list-extensions", "--show-versions"], spec.LaunchArguments);
    }

    /// <summary>The command and its arguments stay separate items, so a path with
    /// a space in it survives. Hand-quoting is what loses one of those.</summary>
    [Fact]
    public void A_shell_command_keeps_every_argument_as_its_own_item()
    {
        var spec = new DevToolCommandSpec("my tool", ["--path", @"C:\Program Files\thing"], Shell: true);

        Assert.Equal(["/c", "my tool", "--path", @"C:\Program Files\thing"], spec.LaunchArguments);
    }

    [Fact]
    public void A_plain_command_is_launched_as_itself()
    {
        var spec = new DevToolCommandSpec("aspire", ["--version"]);

        Assert.Equal("aspire", spec.FileName);
        Assert.Equal(["--version"], spec.LaunchArguments);
    }

    /// <summary>winget writes UTF-8 to a redirected pipe whatever the console code
    /// page is, so the default has to stay UTF-8 — a code-page reader turns its
    /// © into ┬®.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("utf-8")]
    [InlineData("UTF8")]
    public void An_unspecified_encoding_is_utf8(string? declared)
    {
        var spec = new DevToolCommandSpec("winget", ["list"], Encoding: declared);

        Assert.Equal(Encoding.UTF8, spec.OutputEncoding);
    }

    /// <summary><c>wsl.exe</c> writes UTF-16LE with no BOM, and a UTF-8 reader
    /// hands the parser <c>W\0S\0L\0</c> — output that reads as nothing at all
    /// rather than as an error anyone would see.</summary>
    [Theory]
    [InlineData("utf-16le")]
    [InlineData("UTF-16")]
    [InlineData("unicode")]
    public void A_utf16_command_is_read_as_utf16(string declared)
    {
        var spec = new DevToolCommandSpec("wsl", ["--version"], Encoding: declared);

        Assert.Equal(Encoding.Unicode, spec.OutputEncoding);
    }

    /// <summary>The value comes out of a hand-edited catalog, so a typo costs one
    /// command its reader rather than throwing out of the middle of a probe.</summary>
    [Fact]
    public void An_encoding_nobody_recognises_falls_back_to_utf8()
    {
        var spec = new DevToolCommandSpec("wsl", ["--version"], Encoding: "utf-27");

        Assert.Equal(Encoding.UTF8, spec.OutputEncoding);
    }

    // ------------------------------------------------------------------- winget

    /// <summary>
    /// <c>--silent</c> is <c>-h</c> and <c>-s</c> is <c>--source</c>. The two are
    /// one keystroke apart in a line where the wrong one installs from the
    /// Microsoft Store, which needs a signed-in Store account and fails without
    /// one.
    /// </summary>
    [Fact]
    public void A_winget_install_is_silent_exact_and_from_the_winget_source()
    {
        var args = DevToolCommands.WingetInstall("Microsoft.VisualStudioCode").Args;

        Assert.Equal("install", args[0]);
        Assert.Contains("--silent", args);
        Assert.Contains("--exact", args);
        Assert.Contains("--disable-interactivity", args);
        Assert.Contains("--accept-source-agreements", args);
        Assert.Contains("--accept-package-agreements", args);
        Assert.DoesNotContain("-s", args);
        Assert.DoesNotContain("-h", args);

        Assert.Equal("winget", args[Array.IndexOf([.. args], "--source") + 1]);
        Assert.Equal("Microsoft.VisualStudioCode", args[Array.IndexOf([.. args], "--id") + 1]);
    }

    /// <summary>A real catalog id carries a literal <c>+</c>. It reaches the
    /// process through <c>ArgumentList</c> as one item, so nothing has to escape
    /// it.</summary>
    [Fact]
    public void A_winget_id_with_a_plus_in_it_stays_one_argument()
    {
        var args = DevToolCommands.WingetInstall("Microsoft.VCRedist.2015+.x64").LaunchArguments;

        Assert.Contains("Microsoft.VCRedist.2015+.x64", args);
    }

    /// <summary>
    /// A package published through more than one installer needs the catalog to
    /// say which one it means, or winget picks for itself: Claude Desktop's
    /// manifest carries both an exe and an MSIX, and the MSIX is the one that
    /// versions on its own schedule and reads ahead of what winget offers.
    ///
    /// <para>The flag goes after <c>--source</c> and before <c>--silent</c>, where
    /// it sits with the other things that say which package is meant rather than
    /// with the ones that say how the install is to behave.</para>
    /// </summary>
    [Fact]
    public void A_declared_installer_type_is_pinned_on_the_install()
    {
        var args = DevToolCommands.WingetInstall("Anthropic.Claude", "exe").Args;

        var flag = Array.IndexOf([.. args], "--installer-type");

        Assert.Equal("exe", args[flag + 1]);
        Assert.Equal("winget", args[flag - 1]);
        Assert.Equal("--source", args[flag - 2]);
        Assert.Equal("--silent", args[flag + 2]);
    }

    /// <summary>An entry that pinned nothing is the entry every catalog on every
    /// machine already holds, and its command line has to stay the one it has
    /// always been — winget picking its own installer is the documented default,
    /// not something to spell out on every row.</summary>
    [Fact]
    public void An_undeclared_installer_type_leaves_the_install_exactly_as_it_was()
    {
        var pinned = DevToolCommands.WingetInstall("Microsoft.VisualStudioCode", null).Args;
        var plain = DevToolCommands.WingetInstall("Microsoft.VisualStudioCode").Args;

        Assert.DoesNotContain("--installer-type", plain);
        Assert.Equal(plain, pinned);
        Assert.Equal(
            ["install", "--id", "Microsoft.VisualStudioCode", "--exact", "--source", "winget", "--silent", "--accept-source-agreements", "--accept-package-agreements", "--disable-interactivity", "--nowarn"],
            plain);
    }

    /// <summary>Both listings are unfiltered, which is what makes the whole
    /// catalog cost two process launches instead of one per row.</summary>
    [Fact]
    public void The_two_batched_winget_listings_carry_no_package_filter()
    {
        var list = DevToolCommands.WingetList();
        var upgrade = DevToolCommands.WingetUpgrade();

        Assert.DoesNotContain("--id", list.Args);
        Assert.DoesNotContain("--id", upgrade.Args);
        Assert.Contains("--disable-interactivity", list.Args);
        Assert.Contains("--accept-source-agreements", list.Args);

        // Without it, a package whose installed version winget cannot read drops
        // out of the upgrade listing entirely — and those are exactly the MSIX and
        // click-to-run entries that most often have one.
        Assert.Contains("--include-unknown", upgrade.Args);
    }

    [Fact]
    public void A_winget_show_asks_for_one_exact_package()
    {
        var args = DevToolCommands.WingetShow("Anthropic.Claude").Args;

        Assert.Equal("show", args[0]);
        Assert.Contains("--exact", args);
        Assert.Equal("Anthropic.Claude", args[Array.IndexOf([.. args], "--id") + 1]);
    }

    // -------------------------------------------------------------- marketplace

    /// <summary>
    /// 402 and not 914. The extra bit in 914 is <c>IncludeLatestVersionOnly</c>,
    /// which answers with the newest build of any channel — a pre-release for
    /// <c>ms-vscode.PowerShell</c>, while the stable channel the CLI installs sits
    /// several versions below. That is a permanent update offer for a version the
    /// install can never deliver.
    /// </summary>
    [Fact]
    public void The_marketplace_query_asks_for_every_version_rather_than_the_latest_one()
    {
        var query = JsonNode.Parse(DevToolCommands.MarketplaceExtensionQuery(["ms-dotnettools.csharp"]))!;

        Assert.Equal(402, (int)query["flags"]!);
    }

    /// <summary>One call for the whole column: several criteria go in one filter,
    /// so the Available version of thirteen extensions is one round trip.</summary>
    [Fact]
    public void Every_extension_goes_into_one_query()
    {
        var query = JsonNode.Parse(DevToolCommands.MarketplaceExtensionQuery(
        [
            "ms-dotnettools.csharp",
            "ms-vscode.PowerShell",
            "microsoft-aspire.aspire-vscode"
        ]))!;

        var filters = query["filters"]!.AsArray();
        Assert.Single(filters);

        var filter = filters[0]!;
        var criteria = filter["criteria"]!.AsArray();

        Assert.Equal(3, criteria.Count);
        Assert.Equal(3, (int)filter["pageSize"]!);
        Assert.Equal(1, (int)filter["pageNumber"]!);

        // filterType 7 is an exact publisher.name match. Anything else matches by
        // text and brings back the wrong extension.
        Assert.All(criteria, criterion => Assert.Equal(7, (int)criterion!["filterType"]!));
        Assert.Equal(
            ["ms-dotnettools.csharp", "ms-vscode.PowerShell", "microsoft-aspire.aspire-vscode"],
            criteria.Select(criterion => (string)criterion!["value"]!));
    }

    /// <summary>The shape the parser beside it expects, proven end to end rather
    /// than by two files agreeing about a field name.</summary>
    [Fact]
    public void The_query_and_the_response_parser_agree_on_the_extension_id()
    {
        var response = """
            {
              "results": [
                {
                  "extensions": [
                    {
                      "publisher": { "publisherName": "ms-vscode" },
                      "extensionName": "PowerShell",
                      "versions": [
                        { "version": "2026.1.2", "properties": [ { "key": "Microsoft.VisualStudio.Code.PreRelease", "value": "true" } ] },
                        { "version": "2025.4.0", "properties": [] }
                      ]
                    }
                  ]
                }
              ]
            }
            """;

        var versions = DevToolOutput.ParseMarketplaceExtensionVersions(response);

        // The CLI lowercases what it prints, so the lookup has to be blind to case
        // in both directions.
        Assert.Equal("2025.4.0", versions["ms-vscode.powershell"]);
    }

    // ---------------------------------------------------------------- routing

    [Theory]
    [InlineData("plugin:architecture", DevToolKind.Plugin)]
    [InlineData("mcp:jsdotnet.mcp.design", DevToolKind.McpServer)]
    [InlineData("marketplace:jsdotnet-copilot", DevToolKind.Marketplace)]
    [InlineData("app:Microsoft.VisualStudioCode", DevToolKind.Application)]
    public void A_key_routes_to_the_kind_that_minted_it(string key, DevToolKind expected) =>
        Assert.Equal(expected, DevToolConfiguration.KindOf(key));

    /// <summary>The routing this replaced was a ternary whose else was "MCP
    /// server", so an app key was not rejected by it — it was run as an MCP server
    /// against an entry that has no packageId.</summary>
    [Fact]
    public void An_application_key_does_not_route_to_the_mcp_servers()
    {
        var key = DevToolConfiguration.KeyFor(DevToolKind.Application, "Microsoft.VisualStudioCode");

        Assert.NotEqual(DevToolKind.McpServer, DevToolConfiguration.KindOf(key));
        Assert.Equal(("applications", "id", "Microsoft.VisualStudioCode"), DevToolConfiguration.ParseKey(key));
    }

    [Fact]
    public void A_key_with_no_known_prefix_is_refused() =>
        Assert.Throws<ArgumentException>(() => DevToolConfiguration.KindOf("widget:thing"));

    // ------------------------------------------------- Claude Desktop config

    /// <summary>The config the app really writes: a settings store that happens to
    /// hold a server list, with the server list absent until something registers
    /// one.</summary>
    private const string ClaudeDesktopConfig = """
        {
          "preferences": { "theme": "dark", "sendAnalytics": false },
          "coworkUserFilesPath": "D:\\Cowork",
          "globalShortcut": "Ctrl+Alt+Space",
          "features": { "betaThinking": true }
        }
        """;

    /// <summary>
    /// The one that matters. This file is the person's entire Claude Desktop
    /// settings store, and a writer that emitted only <c>mcpServers</c> would be
    /// indistinguishable from a correct one until somebody noticed their
    /// preferences, their shortcut and their Cowork path had gone.
    /// </summary>
    [Fact]
    public void Registering_a_server_leaves_every_other_setting_exactly_as_it_was()
    {
        var root = JsonNode.Parse(ClaudeDesktopConfig)!.AsObject();

        var merged = DevToolClaudeDesktopConfig.MergeServer(root, "guidelines", "jsdotnet-mcp-guidelines", ["--stdio"]);

        Assert.Equal("dark", (string)merged["preferences"]!["theme"]!);
        Assert.False((bool)merged["preferences"]!["sendAnalytics"]!);
        Assert.Equal(@"D:\Cowork", (string)merged["coworkUserFilesPath"]!);
        Assert.Equal("Ctrl+Alt+Space", (string)merged["globalShortcut"]!);
        Assert.True((bool)merged["features"]!["betaThinking"]!);
    }

    /// <summary>An absent <c>mcpServers</c> is zero servers, not a broken file:
    /// the app omits the property entirely until the first registration.</summary>
    [Fact]
    public void A_config_with_no_server_list_gets_one()
    {
        var root = JsonNode.Parse(ClaudeDesktopConfig)!.AsObject();

        Assert.Null(DevToolClaudeDesktopConfig.ReadServer(root, "guidelines"));

        DevToolClaudeDesktopConfig.MergeServer(root, "guidelines", "jsdotnet-mcp-guidelines");

        Assert.Equal("jsdotnet-mcp-guidelines", DevToolClaudeDesktopConfig.ReadServer(root, "guidelines")!.Command);
    }

    /// <summary>A second server is added beside the first rather than in place of
    /// it. The list is an object keyed by name, and rewriting it whole is the
    /// other way to lose somebody's registrations.</summary>
    [Fact]
    public void A_second_server_joins_the_first()
    {
        var root = JsonNode.Parse(ClaudeDesktopConfig)!.AsObject();

        DevToolClaudeDesktopConfig.MergeServer(root, "design", "jsdotnet-mcp-design");
        DevToolClaudeDesktopConfig.MergeServer(root, "guidelines", "jsdotnet-mcp-guidelines", ["--stdio"]);

        Assert.Equal("jsdotnet-mcp-design", DevToolClaudeDesktopConfig.ReadServer(root, "design")!.Command);
        Assert.Equal("jsdotnet-mcp-guidelines --stdio", DevToolClaudeDesktopConfig.ReadServer(root, "guidelines")!.CommandLine);
    }

    /// <summary>The app's own validator takes stdio servers and nothing else, and
    /// is not strict — so a <c>type</c> or a <c>url</c> written here would be
    /// stripped silently rather than reported.</summary>
    [Fact]
    public void A_registration_carries_only_what_the_app_accepts()
    {
        var root = new JsonObject();

        DevToolClaudeDesktopConfig.MergeServer(
            root,
            "guidelines",
            "jsdotnet-mcp-guidelines",
            ["--stdio"],
            new Dictionary<string, string> { ["JSDOTNET_TOKEN"] = "abc" });

        var entry = root["mcpServers"]!["guidelines"]!.AsObject();

        Assert.Equal(["command", "args", "env"], entry.Select(property => property.Key));
        Assert.Equal("abc", (string)entry["env"]!["JSDOTNET_TOKEN"]!);
    }

    /// <summary>No arguments means no <c>args</c> property, rather than an empty
    /// array the app would have to ignore.</summary>
    [Fact]
    public void A_server_with_no_arguments_writes_only_a_command()
    {
        var root = new JsonObject();

        DevToolClaudeDesktopConfig.MergeServer(root, "guidelines", "jsdotnet-mcp-guidelines");

        Assert.Equal(["command"], root["mcpServers"]!["guidelines"]!.AsObject().Select(property => property.Key));
    }

    [Fact]
    public void Removing_a_server_leaves_the_other_settings_and_the_other_servers()
    {
        var root = JsonNode.Parse(ClaudeDesktopConfig)!.AsObject();
        DevToolClaudeDesktopConfig.MergeServer(root, "design", "jsdotnet-mcp-design");
        DevToolClaudeDesktopConfig.MergeServer(root, "guidelines", "jsdotnet-mcp-guidelines");

        DevToolClaudeDesktopConfig.RemoveServer(root, "guidelines");

        Assert.Null(DevToolClaudeDesktopConfig.ReadServer(root, "guidelines"));
        Assert.Equal("jsdotnet-mcp-design", DevToolClaudeDesktopConfig.ReadServer(root, "design")!.Command);
        Assert.Equal("Ctrl+Alt+Space", (string)root["globalShortcut"]!);
    }

    /// <summary>Round-tripped through the serializer the writer uses, because a
    /// merge that only survives in memory is not the property being claimed.</summary>
    [Fact]
    public void The_merged_document_survives_being_written_out()
    {
        var root = JsonNode.Parse(ClaudeDesktopConfig)!.AsObject();
        DevToolClaudeDesktopConfig.MergeServer(root, "guidelines", "jsdotnet-mcp-guidelines", ["--stdio"]);

        var written = JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true });
        var reread = JsonNode.Parse(written)!.AsObject();

        Assert.Equal("dark", (string)reread["preferences"]!["theme"]!);
        Assert.Equal("jsdotnet-mcp-guidelines --stdio", DevToolClaudeDesktopConfig.ReadServer(reread, "guidelines")!.CommandLine);
    }

    /// <summary>Roaming first, then the MSIX redirection of that same folder, then
    /// the older layout. A machine that has been upgraded can carry more than one
    /// of them, so the order is the answer rather than a preference.</summary>
    [Fact]
    public void The_config_is_looked_for_in_the_roaming_folder_first()
    {
        var candidates = DevToolClaudeDesktopConfig.ConfigPathCandidates(@"C:\Users\x\AppData\Roaming", @"C:\Users\x\AppData\Local");

        Assert.Equal(
        [
            @"C:\Users\x\AppData\Roaming\Claude\claude_desktop_config.json",
            @"C:\Users\x\AppData\Local\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Roaming\Claude\claude_desktop_config.json",
            @"C:\Users\x\AppData\Local\Claude-Data\claude_desktop_config.json"
        ],
            candidates);
    }

    /// <summary>Silence means both AI hosts and deliberately not the desktop app:
    /// every entry on every machine is silent, and folding it in would make each
    /// of them claim a registration that was never made.</summary>
    [Fact]
    public void The_desktop_host_has_to_be_asked_for()
    {
        Assert.False(DevToolHosts.Default.HasFlag(DevToolHosts.ClaudeDesktop));
        Assert.True(DevToolOutput.ParseHosts(["claude", "claude-desktop"]).HasFlag(DevToolHosts.ClaudeDesktop));
        Assert.False(DevToolOutput.ParseHosts(["claude"]).HasFlag(DevToolHosts.ClaudeDesktop));
    }

    // -------------------------------------------------------- checklist rows

    /// <summary>
    /// A checklist row and a detect-only package are both permanently "not
    /// installed", and without <see cref="DevToolInfo.Installable"/> both offered
    /// an Install that had nothing to run — and reported the nothing as a failure,
    /// on every sweep, forever.
    /// </summary>
    [Fact]
    public void A_row_with_no_mechanism_offers_nothing()
    {
        var row = ChecklistRow() with { Installable = false };

        Assert.False(row.CanInstall);
        Assert.False(row.CanUpdate);
    }

    [Fact]
    public void A_row_with_a_mechanism_still_offers_an_install_when_it_is_missing()
    {
        Assert.True(ChecklistRow().CanInstall);
    }

    /// <summary>"Up to date" is a claim about something somebody found. A probe
    /// answered by a substring in prose has no version on either side, and a dash
    /// compared against a dash would report the row current whether or not the
    /// machine had done the thing.</summary>
    [Fact]
    public void A_row_with_no_version_at_all_is_not_a_row_that_was_checked()
    {
        var row = ChecklistRow() with
        {
            Installed = true,
            InstalledVersion = DevToolOutput.NoVersion,
            AvailableVersion = DevToolOutput.NoVersion
        };

        Assert.False(row.AvailableVersionKnown);
        Assert.False(row.UpdateAvailable);
    }

    /// <summary>Nothing checked this machine; somebody ticked a box on it. The two
    /// stay separate properties because collapsing them is the lie the whole
    /// manual provider exists to avoid.</summary>
    [Fact]
    public void An_acknowledgement_is_not_an_installation()
    {
        var row = ChecklistRow() with { Acknowledged = true, Installed = false };

        Assert.True(row.Acknowledged);
        Assert.False(row.Installed);
    }

    private static DevToolInfo ChecklistRow() => new(
        DevToolConfiguration.KeyFor(DevToolKind.Application, "dev-drive"),
        DevToolKind.Application,
        "Dev Drive configured",
        "command",
        ConfiguredEnabled: true,
        Installed: false,
        DevToolOutput.NotInstalled,
        DevToolOutput.Unknown,
        "Checklist item: not done yet")
    {
        Hosts = DevToolHosts.None
    };

    /// <summary>The extension is switched off so that the listing asks no marketplace for its version.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_extension_is_the_apps_to_install_with_and_without_vs_code(bool vsCode)
    {
        var row = await ListedAsync("""{ "id": "ms-dotnettools.csharp", "name": "C#", "provider": "vscode-extension", "enabled": false }""", vsCode);

        Assert.Equal(vsCode, row.Installable);
        Assert.True(row.InstalledByApp);
    }

    [Fact]
    public async Task An_extension_the_list_only_detects_is_not_the_apps_to_install()
    {
        var row = await ListedAsync("""{ "id": "ms-dotnettools.csharp", "name": "C#", "provider": "vscode-extension", "detectOnly": true, "enabled": false }""", vsCode: false);

        Assert.False(row.InstalledByApp);
    }

    private static async Task<DevToolInfo> ListedAsync(string application, bool vsCode)
    {
        using var temp = new TemporaryDirectory("backlog-tool-application-tests");
        var path = temp.Combine("ai-tools.json");
        await File.WriteAllTextAsync(path, $$"""{ "applications": [ {{application}} ] }""", TestContext.Current.CancellationToken);
        var service = new DevToolService(path, new VsCodeRunner(vsCode), concurrency: 1) { Pc = TestMachine.DevPc, PcConfigPath = temp.Combine("this-pc.json") };

        return Assert.Single((await service.ListAsync(TestContext.Current.CancellationToken)).Tools);
    }

    /// <summary>A PC where only <c>code</c> may answer, listing no extension.</summary>
    private sealed class VsCodeRunner(bool vsCode) : IDevToolProcessRunner
    {
        public Task<DevToolProcessResult> RunAsync(DevToolProcessLaunch launch, CancellationToken ct) =>
            Task.FromResult(new DevToolProcessResult(vsCode && launch.Arguments.Contains("code") ? 0 : 1, string.Empty, string.Empty));
    }

    // ------------------------------------------------------- catalog entries

    /// <summary>A checklist row is a command entry that declined to say how to
    /// install itself, rather than a fourth provider every switch would have to
    /// know about.</summary>
    [Fact]
    public void An_entry_with_no_install_block_reads_as_a_checklist_row()
    {
        var entry = JsonNode.Parse("""
            {
              "id": "dev-drive",
              "name": "Dev Drive configured",
              "provider": "command",
              "enabled": true,
              "detect": { "command": "fsutil", "args": ["devdrv", "query", "D:"], "expect": "trusted Dev Drive" }
            }
            """)!.AsObject();

        var application = DevToolConfiguration.ReadApplication(entry)!;

        Assert.Equal(DevToolProvider.Command, application.Provider);
        Assert.Null(application.Install);
        Assert.Equal("trusted Dev Drive", application.Detect!.Expect);
        Assert.True(application.ProviderRecognised);
    }

    /// <summary>A provider nobody here knows parks on manual, so nothing is run on
    /// its behalf — and the row still appears, because a dropped entry would hide
    /// a typo in a hand-edited file behind an inventory that looked complete.</summary>
    [Fact]
    public void An_unknown_provider_runs_nothing_and_says_so()
    {
        var entry = JsonNode.Parse("""
            { "id": "thing", "name": "Thing", "provider": "chocolatey", "enabled": true }
            """)!.AsObject();

        var application = DevToolConfiguration.ReadApplication(entry)!;

        Assert.Equal(DevToolProvider.Manual, application.Provider);
        Assert.False(application.ProviderRecognised);
        Assert.Equal("chocolatey", application.DeclaredProvider);
    }

    /// <summary>The two facts about running a process that only the entry knows,
    /// read straight off the catalog rather than guessed per command.</summary>
    [Fact]
    public void A_declared_command_carries_its_shell_and_its_encoding()
    {
        var entry = JsonNode.Parse("""
            {
              "id": "wsl",
              "name": "WSL",
              "provider": "command",
              "enabled": true,
              "detect": { "command": "wsl", "args": ["--version"], "encoding": "utf-16le" },
              "install": { "command": "code", "args": ["--install-extension", "x"], "shell": true }
            }
            """)!.AsObject();

        var application = DevToolConfiguration.ReadApplication(entry)!;

        Assert.Equal(Encoding.Unicode, application.Detect!.OutputEncoding);
        Assert.Equal("wsl", application.Detect.FileName);
        Assert.Equal("cmd.exe", application.Install!.FileName);
        Assert.Equal(["/c", "code", "--install-extension", "x"], application.Install.LaunchArguments);
    }

    /// <summary>The optional third command beside detect and install. A declared
    /// command has no package manager to ask what the newest version is, so an
    /// entry that can answer that itself — a deployed service against the
    /// repository it is built from — declares the command that answers it, and
    /// the row gains the Available column every other provider already has.</summary>
    [Fact]
    public void A_declared_available_command_is_read_beside_detect()
    {
        var entry = JsonNode.Parse("""
            {
              "id": "backlog-sync-service",
              "name": "Backlog sync service",
              "provider": "command",
              "enabled": true,
              "detect":    { "command": "pwsh", "args": ["-File", "Get-SyncServiceVersion.ps1", "-Side", "deployed"] },
              "available": { "command": "pwsh", "args": ["-File", "Get-SyncServiceVersion.ps1", "-Side", "wanted"] },
              "install":   { "command": "pwsh", "args": ["-File", "Deploy-Azure.ps1", "-Component", "sync", "-Mode", "deploy"] }
            }
            """)!.AsObject();

        var application = DevToolConfiguration.ReadApplication(entry)!;

        Assert.Equal(DevToolProvider.Command, application.Provider);
        Assert.NotNull(application.Available);
        Assert.Equal("pwsh", application.Available.Command);
        Assert.Equal(["-File", "Get-SyncServiceVersion.ps1", "-Side", "wanted"], application.Available.Args);
        Assert.NotNull(application.Install);
    }

    /// <summary>Every entry on every machine predates the property, and each of
    /// them keeps the row it always had: detect through the version reader, and
    /// an Available column that says nothing was looked up.</summary>
    [Fact]
    public void An_entry_without_an_available_command_reads_none()
    {
        var entry = JsonNode.Parse("""
            {
              "id": "aspire",
              "name": "Aspire CLI",
              "provider": "command",
              "enabled": true,
              "detect": { "command": "aspire", "args": ["--version"] }
            }
            """)!.AsObject();

        Assert.Null(DevToolConfiguration.ReadApplication(entry)!.Available);
    }

    /// <summary>The pin is carried through as the catalog spelled it. Nothing here
    /// validates it against a list of installer types, because winget owns that
    /// vocabulary and rejects a value it does not know itself.</summary>
    [Fact]
    public void A_declared_installer_type_is_read_onto_the_entry()
    {
        var entry = JsonNode.Parse("""
            {
              "id": "Anthropic.Claude",
              "name": "Claude Desktop",
              "provider": "winget",
              "installerType": "exe",
              "enabled": true
            }
            """)!.AsObject();

        var application = DevToolConfiguration.ReadApplication(entry)!;

        Assert.Equal("exe", application.InstallerType);
    }

    /// <summary>A property left blank in a hand-edited file said nothing, and
    /// nothing is what the record has to carry: a <c>--installer-type</c> with an
    /// empty value behind it would fail the install rather than default to the
    /// behaviour the blank row plainly meant.</summary>
    [Fact]
    public void A_blank_installer_type_reads_as_none_declared()
    {
        var entry = JsonNode.Parse("""
            {
              "id": "Anthropic.Claude",
              "name": "Claude Desktop",
              "provider": "winget",
              "installerType": "   ",
              "enabled": true
            }
            """)!.AsObject();

        var application = DevToolConfiguration.ReadApplication(entry)!;

        Assert.Null(application.InstallerType);
    }
}

/// <summary>
/// The order a refresh reads its sources in, which is the half of "Check for
/// updates" that decides whether either version column means anything.
///
/// <para>The pane re-read every source and refreshed none of them: no
/// <c>plugin marketplace update</c> before <c>plugin list --json</c>, no
/// <c>source update</c> before <c>winget list</c>, and no <c>fetch</c> before a
/// repository row's two commits. Every column was therefore as old as whatever
/// cache last happened to be written, and pressing the button changed nothing
/// about that.</para>
///
/// <para>Asserted as an ordered sequence of specs rather than through the
/// service, for the reason the argument lists above are: the ordering is the
/// whole fix, and it is exactly the thing a mocked process would have agreed
/// with either way.</para>
/// </summary>
public class DevToolRefreshPlanTests
{
    /// <summary>
    /// The source is updated before either listing is read. Both listings answer
    /// out of the local source index, so a stale index reports a stale Available
    /// column for every package at once.
    ///
    /// <para>The refresh step is asserted whole rather than by prefix, because a
    /// prefix is what let it ship carrying <c>--accept-source-agreements</c>.
    /// That flag is fine on every other winget call in
    /// <see cref="DevToolCommands"/> and rejected outright by this one — the only
    /// options <c>winget source update</c> takes are <c>--wait</c>,
    /// <c>--logs</c>, <c>--verbose</c>, <c>--nowarn</c>,
    /// <c>--disable-interactivity</c>, <c>--proxy</c> and <c>--no-proxy</c> — so
    /// argument parsing failed before the pull was attempted and the winget half
    /// of the refresh never happened, while
    /// <c>StartsWith("winget source update")</c> passed.</para>
    /// </summary>
    [Fact]
    public void A_winget_refresh_updates_the_source_before_reading_either_listing()
    {
        var steps = DevToolRefresh.WingetInventory().Select(Line).ToArray();

        Assert.Equal("winget --version", steps[0]);
        Assert.Equal("winget source update --name winget --disable-interactivity", steps[1]);
        Assert.StartsWith("winget list", steps[2], StringComparison.Ordinal);
        Assert.StartsWith("winget upgrade", steps[3], StringComparison.Ordinal);
        Assert.Equal(4, steps.Length);
    }

    /// <summary>The remote is fetched before either commit is read, and the
    /// remote side is read from what that fetch just wrote rather than from a
    /// second network call that could answer about a different tip.</summary>
    [Fact]
    public void A_repository_refresh_fetches_before_it_compares_two_commits()
    {
        var steps = DevToolRefresh.Repository(@"C:\repos\copilot", artifactPath: null).Select(Line).ToArray();

        Assert.Equal(
            [
                @"git -C C:\repos\copilot fetch origin --quiet",
                @"git -C C:\repos\copilot log -1 --format=%H HEAD",
                @"git -C C:\repos\copilot log -1 --format=%H FETCH_HEAD"
            ],
            steps);
    }

    /// <summary>
    /// The subtree the row's artifacts actually come from scopes both commits.
    ///
    /// <para>This is the reported defect: <c>copilot-app-canvases</c> installs one
    /// folder out of a repository that carries twenty plugins, and the mirror's
    /// HEAD moves on every commit to any of them. Compared whole, the row
    /// announced an update whenever anything at all changed in that repository —
    /// which is why the machine "already had" the newer version.</para>
    /// </summary>
    [Fact]
    public void A_repository_row_is_versioned_by_the_subtree_its_artifacts_come_from()
    {
        var steps = DevToolRefresh
            .Repository(@"C:\repos\copilot", @"plugins\copilot-app\extensions")
            .Select(Line)
            .ToArray();

        // Forward slashes: a backslash in a pathspec is an escape to git, not a
        // separator, and the catalog is hand-written in Windows form.
        Assert.Equal(@"git -C C:\repos\copilot log -1 --format=%H HEAD -- plugins/copilot-app/extensions", steps[1]);
        Assert.Equal(@"git -C C:\repos\copilot log -1 --format=%H FETCH_HEAD -- plugins/copilot-app/extensions", steps[2]);
    }

    /// <summary>The two catalog fields nothing read. Whichever of them an entry
    /// carries is the subtree its artifacts come from, and a row that reads
    /// neither is comparing the whole repository against itself.</summary>
    [Theory]
    [InlineData(@"plugins\copilot-app\extensions", null, "plugins/copilot-app/extensions")]
    [InlineData(null, @"plugins\guidelines\skills", "plugins/guidelines/skills")]
    [InlineData(null, null, null)]
    [InlineData("", "   ", null)]
    public void The_artifact_subtree_comes_from_whichever_path_the_entry_declares(
        string? extensionsPath,
        string? skillsPath,
        string? expected) =>
        Assert.Equal(expected, DevToolRefresh.ArtifactPath(extensionsPath, skillsPath));

    /// <summary>Every step of every plan is a spec, which is what puts its
    /// arguments, exit code and captured output in the pane's transcript — the
    /// only place a column that looks stale can be explained.</summary>
    [Fact]
    public void Every_refresh_step_is_a_loggable_command_spec()
    {
        var steps = DevToolRefresh.WingetInventory()
            .Concat(DevToolRefresh.Repository(@"C:\repos\copilot", "plugins"))
            .ToArray();

        Assert.All(steps, step => Assert.False(string.IsNullOrWhiteSpace(step.FileName)));
        Assert.All(steps, step => Assert.NotEmpty(step.LaunchArguments));
    }

    private static string Line(DevToolCommandSpec spec) => string.Join(' ', new[] { spec.Command }.Concat(spec.Args));
}
