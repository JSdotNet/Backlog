using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Backlog.Modules.DevPc.UnitTests.Setup;

/// <summary>
/// The scripts of <c>.tools/scripts/</c> that do for the AI tools what a plugin row does not
/// (.devbook/domain/dev-pc-management/features.md#claude-steps), each run in Windows PowerShell as the
/// app runs it. Every folder is a temporary one, <c>claude</c> is a stand-in that logs its calls, and
/// the only programs closed are copies the test started itself.
/// </summary>
public sealed class AiToolScriptTests : IDisposable
{
    private const string List = """
        {
          "claude": { "marketplaces": [
            { "name": "new-market", "source": "SOURCE", "previousNames": ["old-market"] },
            { "name": "other-market", "source": "https://example.invalid/other.git" } ] },
          "plugins": [
            { "name": "alpha", "enabled": ["claude", "herdr"], "claudePermissions": { "allow": ["Bash(gh pr *)", "Read"], "deny": ["Bash(git push -f *)"] } },
            { "name": "beta", "hosts": ["claude", "herdr"], "enabled": true, "claudeMarketplace": "other-market" },
            { "name": "gamma", "enabled": ["claude"] },
            { "name": "delta", "hosts": ["copilot"], "enabled": true },
            { "name": "epsilon", "enabled": true, "kind": "repository-skills" } ]
        }
        """;

    private readonly TemporaryDirectory _temp;

    public AiToolScriptTests()
    {
        // Before the folder, which a skipped constructor would leave behind.
        ScriptProcess.RequireScripts();
        _temp = new("devpcs-ai-scripts");

        Directory.CreateDirectory(Own);
        Directory.CreateDirectory(Herdr);
        Directory.CreateDirectory(Source);
        File.WriteAllText(ListPath, List.Replace("SOURCE", Source.Replace(@"\", @"\\", StringComparison.Ordinal), StringComparison.Ordinal));
        WriteThisPc();

        GitHubCli("exit /b 4");

        // Logs the config folder, the current folder and the arguments; answers the two lists from files, which
        // a remove or an add replaces with those a test put in "after remove" or "after add".
        File.WriteAllText(Claude, """
            @echo off
            >>"%FAKE_CLAUDE_LOG%" echo %CLAUDE_CONFIG_DIR%;%CD%;%*
            if "%~1 %~2 %~3"=="plugin marketplace list" type "%CLAUDE_CONFIG_DIR%\marketplaces.json" 2>nul
            if "%~1 %~2"=="plugin list" type "%CLAUDE_CONFIG_DIR%\plugins.json" 2>nul
            if "%~1 %~2"=="%FAKE_CLAUDE_FAILS%" exit /b 1
            if "%~1 %~2 %~3"=="%FAKE_CLAUDE_FAILS%" exit /b 1
            if "%~1 %~2"=="plugin marketplace" copy /y "%CLAUDE_CONFIG_DIR%\after %~3\*" "%CLAUDE_CONFIG_DIR%" >nul 2>nul
            exit /b 0
            """.ReplaceLineEndings("\r\n"));
    }

    public void Dispose() => _temp.Dispose();

    private string Own => _temp.Combine("own claude");

    private string Herdr => _temp.Combine("herdr account");

    private string Source => _temp.Combine("source");

    private string ListPath => _temp.Combine("ai-tools.json");

    private string ThisPcPath => _temp.Combine("this-pc.json");

    private string Claude => _temp.Combine("claude.cmd");

    /// <summary>Stands in for the GitHub CLI; one that is not signed in unless <see cref="GitHubCli"/> says otherwise.</summary>
    private string Gh => _temp.Combine("gh.cmd");

    private string Manifests => _temp.Combine("manifests");

    private string Log => _temp.Combine("claude.log");

    // ---- Claude's rules --------------------------------------------------------------------------

    [Fact]
    public void Rules_are_added_once_and_everything_else_in_the_settings_is_kept()
    {
        RequirePwsh();
        Installed(Own, "alpha@new-market");
        Installed(Herdr, "alpha@new-market");
        var settings = Path.Combine(Own, "settings.json");
        File.WriteAllText(settings, """{ "since": "2026-01-02T03:04:05Z", "permissions": { "allow": ["Mine", "Read"], "ask": ["Edit"] }, "last": "é <&>" }""");

        Assert.Equal(1, Run("merge-claudepermissions.ps1", check: true).Exit);
        Assert.DoesNotContain("gh pr", File.ReadAllText(settings), StringComparison.Ordinal);

        Succeeds(Run("merge-claudepermissions.ps1"));

        var text = File.ReadAllText(settings);
        var root = JsonNode.Parse(text)!;
        Assert.Equal(["Mine", "Read", "Bash(gh pr *)"], Strings(root["permissions"]!["allow"]));
        Assert.Equal(["Bash(git push -f *)"], Strings(root["permissions"]!["deny"]));
        Assert.Equal(["Edit"], Strings(root["permissions"]!["ask"]));
        Assert.Contains("\"2026-01-02T03:04:05Z\"", text, StringComparison.Ordinal);
        Assert.Contains("é <&>", text, StringComparison.Ordinal);
        Assert.Equal(["Bash(gh pr *)", "Read"], Strings(JsonNode.Parse(File.ReadAllText(Path.Combine(Herdr, "settings.json")))!["permissions"]!["allow"]));

        Succeeds(Run("merge-claudepermissions.ps1", check: true));
        Succeeds(Run("merge-claudepermissions.ps1"));
        Assert.Equal(text, File.ReadAllText(settings));
    }

    [Fact]
    public void Rules_wait_for_their_plugin_and_an_unreadable_settings_file_stays_as_it_is()
    {
        RequirePwsh();
        Installed(Herdr, "alpha@new-market");
        File.WriteAllText(Path.Combine(Herdr, "settings.json"), "{ not json");

        var result = Run("merge-claudepermissions.ps1");

        Assert.Equal(1, result.Exit);
        Assert.Contains("alpha@new-market is not installed", result.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(Own, "settings.json")));
        Assert.Equal("{ not json", File.ReadAllText(Path.Combine(Herdr, "settings.json")));
    }

    [Fact]
    public void Rules_go_to_the_file_a_shared_settings_link_leads_to()
    {
        RequirePwsh();
        Installed(Herdr, "alpha@new-market");
        Installed(Own, "alpha@new-market");
        var shared = _temp.Combine("shared.json");
        var link = Path.Combine(Herdr, "settings.json");
        File.WriteAllText(shared, "{}");
        DirectoryLinks.CreateFileLinkOrSkip(link, shared);

        Succeeds(Run("merge-claudepermissions.ps1"));

        Assert.NotNull(new FileInfo(link).LinkTarget);
        Assert.Contains("Bash(gh pr *)", File.ReadAllText(shared), StringComparison.Ordinal);
    }

    // ---- herdr's plugins -------------------------------------------------------------------------

    [Fact]
    public void Each_herdr_account_gets_the_plugins_on_for_herdr_and_loses_those_that_are_off()
    {
        var second = _temp.Combine("second account");
        Directory.CreateDirectory(second);
        WriteThisPc(accounts: [Herdr, second, _temp.Combine("gone")]);
        var copy = Path.Combine(Herdr, "plugins", "cache", "new-market", "alpha", "1.0.0");
        Directory.CreateDirectory(copy);
        File.WriteAllText(Path.Combine(Herdr, "marketplaces.json"), """[ { "name": "new-market" } ]""");
        Plugins(Herdr, ("alpha@new-market", "user", false, copy), ("gamma@new-market", "user", true, null), ("mine@elsewhere", "user", true, null));

        Assert.Equal(1, Run("update-herdrplugins.ps1", check: true).Exit);
        Assert.All(Calls(), call => Assert.EndsWith("--json", call, StringComparison.Ordinal));
        File.Delete(Log);

        Succeeds(Run("update-herdrplugins.ps1"));

        Assert.Equal(
            [
                "plugin marketplace update new-market",
                "plugin marketplace add https://example.invalid/other.git",
                "plugin update alpha@new-market",
                "plugin enable alpha@new-market",
                "plugin install beta@other-market --scope user",
                "plugin uninstall gamma@new-market --scope user",
            ],
            Changes(Herdr));
        Assert.Equal(
            [
                $"plugin marketplace add {Source}",
                "plugin marketplace add https://example.invalid/other.git",
                "plugin install alpha@new-market --scope user",
                "plugin install beta@other-market --scope user",
            ],
            Changes(second));
        Assert.Empty(Changes(Own));
        Assert.False(Directory.Exists(copy));
        Assert.False(Directory.Exists(_temp.Combine("gone")));
    }

    [Fact]
    public void This_pcs_own_choice_goes_before_the_lists()
    {
        WriteThisPc(plugins: """[ { "name": "beta", "enabled": false } ]""");
        Plugins(Herdr, ("alpha@new-market", "user", true, null));

        Succeeds(Run("update-herdrplugins.ps1", check: true));
    }

    [Fact]
    public void A_failed_update_fails_the_step_and_puts_the_plugins_copy_back()
    {
        var copy = Path.Combine(Herdr, "plugins", "cache", "new-market", "alpha", "1.0.0");
        Directory.CreateDirectory(copy);
        File.WriteAllText(Path.Combine(copy, "plugin.json"), "{}");
        Plugins(Herdr, ("alpha@new-market", "user", true, copy));

        var result = Run("update-herdrplugins.ps1", fails: "plugin update");

        Assert.Equal(1, result.Exit);
        Assert.Contains("alpha@new-market", result.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(copy, "plugin.json")));
        Assert.Contains("plugin install beta@other-market --scope user", Changes(Herdr));
    }

    [Fact]
    public void Without_a_herdr_account_there_is_nothing_to_do()
    {
        WriteThisPc(accounts: []);

        Succeeds(Run("update-herdrplugins.ps1", check: true));
        Assert.Empty(Calls());
    }

    [Theory]
    [InlineData("1.0.0", "1.0.1")]
    [InlineData("1.9.0", "1.10.0")]
    public void The_check_notices_a_plugin_its_source_has_a_newer_version_of(string installed, string published)
    {
        AlphaInHerdr(installed, $$"""{ "name": "alpha", "version": "{{published}}" }""");

        var check = Run("update-herdrplugins.ps1", check: true);

        Assert.Equal(1, check.Exit);
        Assert.Contains($"alpha@new-market in {Herdr} is version {installed}, its source has {published}", check.Output, StringComparison.Ordinal);
        Assert.Empty(Changes(Herdr));
    }

    [Theory]
    [InlineData("1.0.0", "1.0.0")]
    [InlineData("1.1.0", "1.0.0")]
    [InlineData("1.0", "1.0.0")]
    public void The_check_passes_a_plugin_that_is_not_behind_its_source(string installed, string published)
    {
        AlphaInHerdr(installed, $$"""{ "name": "alpha", "version": "{{published}}" }""");

        Succeeds(Run("update-herdrplugins.ps1", check: true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a manifest")]
    [InlineData("""{ "name": "alpha" }""")]
    [InlineData("""{ "name": "alpha", "version": "next" }""")]
    public void The_check_only_notes_a_version_it_cannot_read(string? manifest)
    {
        AlphaInHerdr("1.0.0", manifest);

        var check = Run("update-herdrplugins.ps1", check: true);

        Succeeds(check);
        Assert.Contains("Cannot tell whether alpha@new-market is up to date", check.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_check_asks_the_signed_in_github_cli_for_a_plugin_of_a_private_repository()
    {
        AlphaInHerdr("1.0.0", manifest: null);
        GitHubCli("""
            >"%~dp0gh.log" echo %GH_PROMPT_DISABLED%;%*
            echo { "name": "alpha", "version": "1.2.0" }
            """);

        var check = Run("update-herdrplugins.ps1", check: true);

        Assert.Equal(1, check.Exit);
        Assert.Contains($"alpha@new-market in {Herdr} is version 1.0.0, its source has 1.2.0", check.Output, StringComparison.Ordinal);
        Assert.Equal(
            """1;api repos/owner/repo/contents/plugins/alpha/.claude-plugin/plugin.json -H "Accept: application/vnd.github.raw" """.Trim(),
            File.ReadAllText(_temp.Combine("gh.log")).Trim());
    }

    [Fact]
    public void The_check_leaves_the_github_cli_alone_for_a_manifest_anyone_can_read()
    {
        AlphaInHerdr("1.0.0", """{ "version": "1.0.0" }""");
        GitHubCli("""echo { "version": "9.0.0" }""");

        Succeeds(Run("update-herdrplugins.ps1", check: true));
    }

    [Fact]
    public void A_github_cli_that_fails_leaves_the_version_unknown_without_its_error_text()
    {
        AlphaInHerdr("1.0.0", manifest: null);
        GitHubCli("""
            echo { "message": "gh-said-this", "version": "9.0.0" }
            echo gh-said-this 1>&2
            exit /b 4
            """);

        var check = Run("update-herdrplugins.ps1", check: true);

        Succeeds(check);
        Assert.Contains("Cannot tell whether alpha@new-market is up to date", check.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("gh-said-this", check.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_github_cli_that_hangs_does_not_take_the_checks_minute()
    {
        AlphaInHerdr("1.0.0", manifest: null);
        // taskkill ends the ping before the cmd that waits for it, which could still run a next line.
        GitHubCli("""
            ping -n 60 127.0.0.1 >nul && >"%~dp0gh.ended" echo ended
            """);

        var check = Run("update-herdrplugins.ps1", check: true);

        Succeeds(check);
        Assert.Contains("Cannot tell whether alpha@new-market is up to date", check.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(_temp.Combine("gh.ended")), "The check waited for the GitHub CLI to end.");
    }

    [Fact]
    public async Task The_check_reads_a_manifest_from_a_web_address()
    {
        AlphaInHerdr("1.0.0", manifest: null);
        const string manifest = """{ "version": "1.2.0" }""";
        using var site = new Site(manifest, manifest.Length);

        var check = await Task.Run(() => Run("update-herdrplugins.ps1", check: true, manifests: site.Address), TestContext.Current.CancellationToken);

        Assert.Equal(1, check.Exit);
        Assert.Contains($"alpha@new-market in {Herdr} is version 1.0.0, its source has 1.2.0", check.Output, StringComparison.Ordinal);
    }

    // Without a limit on the whole read the script outlives ScriptProcess.Deadline.
    [Theory]
    [InlineData("powershell.exe")]
    [InlineData("pwsh")]
    public async Task A_manifest_that_stops_halfway_is_not_waited_for(string shell)
    {
        if (shell is "pwsh") RequirePwsh();
        AlphaInHerdr("1.0.0", manifest: null);
        using var site = new Site("""{ "version": """, 1000);

        var check = await Task.Run(() => Run("update-herdrplugins.ps1", check: true, shell: shell, manifests: site.Address), TestContext.Current.CancellationToken);

        Succeeds(check);
        Assert.Contains("Cannot tell whether alpha@new-market is up to date", check.Output, StringComparison.Ordinal);
    }

    // ---- herdr's MCP servers ---------------------------------------------------------------------

    private const string Servers = """
        [
          { "name": "tools", "command": "dnx", "hosts": ["claude", "herdr"], "enabled": true,
            "claude": { "name": "claude-tools", "command": "dnx", "args": ["Example.Mcp", "--yes", "two words"] } },
          { "name": "web", "enabled": true, "claude": { "url": "https://example.invalid/mcp" } },
          { "name": "claude-only", "hosts": ["claude"], "enabled": true, "claude": { "command": "one" } },
          { "name": "labelled", "enabled": ["claude"], "claude": { "command": "two" } },
          { "name": "off", "enabled": false, "claude": { "command": "three" } },
          { "name": "other-hosts", "command": "four", "enabled": true } ]
        """;

    private const string AddTools = "mcp add --scope user claude-tools -- dnx Example.Mcp --yes two words";

    private const string AddWeb = "mcp add --transport http --scope user web https://example.invalid/mcp";

    // As Claude writes it: two folders that differ only in case, which ConvertFrom-Json refuses.
    private const string Registered = """
        { "projects": { "C:/One": {}, "c:/one": {} }, "mcpServers": {
          "claude-tools": { "type": "stdio", "command": "dnx", "args": ["Example.Mcp", "--yes", "two words"], "env": {} },
          "web": { "type": "http", "url": "https://example.invalid/mcp" },
          "mine": { "type": "stdio", "command": "mine" } } }
        """;

    [Fact]
    public void Each_herdr_account_gets_the_servers_on_for_herdr()
    {
        var second = _temp.Combine("second account");
        Directory.CreateDirectory(second);
        WriteThisPc(accounts: [Herdr, second]);
        WriteServers();

        var check = Run("update-herdrplugins.ps1", check: true);

        Assert.Equal(1, check.Exit);
        Assert.Contains($"MCP server claude-tools is not registered in {Herdr}", check.Output, StringComparison.Ordinal);
        Assert.Contains($"MCP server web is not registered in {second}", check.Output, StringComparison.Ordinal);
        Assert.Empty(ServerChanges(Herdr));

        Succeeds(Run("update-herdrplugins.ps1"));

        Assert.Equal([AddTools, AddWeb], ServerChanges(Herdr));
        Assert.Equal([AddTools, AddWeb], ServerChanges(second));
        Assert.Empty(ServerChanges(Own));
    }

    // PowerShell 7 too, where a person may run the script and the account's file is read in another way.
    [Theory]
    [InlineData("powershell.exe")]
    [InlineData("pwsh")]
    public void Servers_that_are_registered_as_the_list_has_them_are_left_alone(string shell)
    {
        if (shell is "pwsh") RequirePwsh();
        WriteServers();
        PluginsOnForHerdr();
        File.WriteAllText(Account, Registered);

        Succeeds(Run("update-herdrplugins.ps1", check: true, shell: shell));
        Succeeds(Run("update-herdrplugins.ps1", shell: shell));

        Assert.Empty(ServerChanges(Herdr));
    }

    [Theory]
    [InlineData("\"command\": \"dnx\"", "\"command\": \"old\"", "claude-tools", AddTools)]
    [InlineData("\"--yes\", ", "", "claude-tools", AddTools)]
    [InlineData("example.invalid/mcp", "old.invalid/mcp", "web", AddWeb)]
    public void A_server_registered_otherwise_than_the_list_has_it_is_registered_again(string listed, string registered, string name, string add)
    {
        WriteServers();
        PluginsOnForHerdr();
        File.WriteAllText(Account, Registered.Replace(listed, registered, StringComparison.Ordinal));

        var check = Run("update-herdrplugins.ps1", check: true);

        Assert.Equal(1, check.Exit);
        Assert.Contains($"MCP server {name} in {Herdr} is registered otherwise than the list has it", check.Output, StringComparison.Ordinal);

        Succeeds(Run("update-herdrplugins.ps1"));

        Assert.Equal([$"mcp remove {name} --scope user", add], ServerChanges(Herdr));
    }

    [Theory]
    [InlineData("\"env\": {}", "\"env\": { \"MODE\": \"kept-value\" }", "\"command\": \"dnx\"", "\"command\": \"old\"", "claude-tools", "env")]
    [InlineData("\"type\": \"http\",", "\"type\": \"http\", \"headers\": { \"X-Mode\": \"kept-value\" },", "example.invalid/mcp", "old.invalid/mcp", "web", "headers")]
    public void A_server_that_holds_more_than_the_list_knows_is_named_and_left_alone(string empty, string own, string listed, string registered, string name, string property)
    {
        WriteServers();
        PluginsOnForHerdr();
        File.WriteAllText(Account, Registered.Replace(empty, own, StringComparison.Ordinal).Replace(listed, registered, StringComparison.Ordinal));

        foreach (var result in new[] { Run("update-herdrplugins.ps1", check: true), Run("update-herdrplugins.ps1") })
        {
            Succeeds(result);
            Assert.Contains($"MCP server {name} in {Herdr} differs from the list, and is left as it is because it also holds {property}", result.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("kept-value", result.Output, StringComparison.Ordinal);
        }

        Assert.Empty(ServerChanges(Herdr));
    }

    [Theory]
    [InlineData("two words", "a&b", "claude-tools", AddWeb)]
    [InlineData("two words", "%PATH%", "claude-tools", AddWeb)]
    [InlineData("example.invalid/mcp", "example.invalid/mcp?a=1&b=2", "web", AddTools)]
    public void A_server_a_command_file_would_read_wrong_is_skipped_with_a_note(string value, string special, string name, string other)
    {
        WriteServers();
        PluginsOnForHerdr();
        File.WriteAllText(ListPath, File.ReadAllText(ListPath).Replace(value, special, StringComparison.Ordinal));

        var result = Run("update-herdrplugins.ps1");

        Succeeds(result);
        Assert.Contains($"MCP server {name} skipped", result.Output, StringComparison.Ordinal);
        Assert.Equal([other], ServerChanges(Herdr));
    }

    [Fact]
    public void This_pcs_own_choice_of_a_server_goes_before_the_lists()
    {
        WriteServers();
        PluginsOnForHerdr();
        File.WriteAllText(
            ThisPcPath,
            $$"""{ "herdr": { "accounts": {{JsonSerializer.Serialize(new[] { Herdr })}} }, "mcpServers": [ { "name": "tools", "enabled": false }, { "name": "off", "enabled": true } ] }""");

        Succeeds(Run("update-herdrplugins.ps1"));

        Assert.Equal([AddWeb, "mcp add --scope user off -- three"], ServerChanges(Herdr));
    }

    [Fact]
    public void A_registered_server_that_is_off_for_herdr_is_noted_and_left_alone()
    {
        WriteServers();
        PluginsOnForHerdr();
        File.WriteAllText(Account, Registered.Replace("\"mine\": {", "\"labelled\": {", StringComparison.Ordinal));

        var check = Run("update-herdrplugins.ps1", check: true);

        Succeeds(check);
        Assert.Contains($"MCP server labelled is off for herdr, and is left registered in {Herdr}", check.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void An_account_file_that_cannot_be_read_fails_without_its_content()
    {
        WriteServers();
        PluginsOnForHerdr();
        File.WriteAllText(Account, """{ "oauthAccount": "made-up-value", """);

        foreach (var result in new[] { Run("update-herdrplugins.ps1", check: true), Run("update-herdrplugins.ps1") })
        {
            Assert.Equal(1, result.Exit);
            Assert.Contains(Unwrapped($"{Account} cannot be read"), Unwrapped(result.Output), StringComparison.Ordinal);
            Assert.DoesNotContain("made-up-value", result.Output, StringComparison.Ordinal);
        }

        Assert.Empty(ServerChanges(Herdr));
    }

    [Fact]
    public void A_server_that_could_not_be_registered_fails_the_step()
    {
        WriteServers();
        PluginsOnForHerdr();

        var result = Run("update-herdrplugins.ps1", fails: "mcp add");

        Assert.Equal(1, result.Exit);
        Assert.Contains(Unwrapped($"MCP server claude-tools in {Herdr}"), Unwrapped(result.Output), StringComparison.Ordinal);
    }

    // ---- A moved marketplace ---------------------------------------------------------------------

    private const string OldSource = "https://old.invalid/market.git";

    [Fact]
    public void A_moved_marketplace_is_added_again_and_its_plugins_come_back_as_they_were()
    {
        MovedInHerdr();

        var check = Run("update-herdrplugins.ps1", check: true);

        Assert.Equal(1, check.Exit);
        Assert.Contains($"marketplace new-market in {Herdr} is registered from {OldSource}, the list has {Source}", check.Output, StringComparison.Ordinal);
        Assert.Empty(Changes(Herdr));
        Assert.False(File.Exists(Unfinished));

        Succeeds(Run("update-herdrplugins.ps1"));

        Assert.Equal(
            [
                "plugin marketplace remove new-market",
                $"plugin marketplace add {Source}",
                "plugin install mine@new-market --scope user",
                "plugin install quiet@new-market --scope user",
                "plugin disable quiet@new-market",
                "plugin marketplace update other-market",
                "plugin install alpha@new-market --scope user",
                "plugin update beta@other-market",
            ],
            Changes(Herdr));
        Assert.Empty(Directory.GetDirectories(Path.Combine(Herdr, "plugins", "cache")));

        FollowedInHerdr(quietEnabled: false);
        Succeeds(Run("update-herdrplugins.ps1", check: true));
    }

    [Fact]
    public void A_copy_a_program_uses_does_not_stop_a_move()
    {
        MovedInHerdr();
        using var inUse = File.Open(OldCopy, FileMode.Open, FileAccess.Read, FileShare.Read);

        var result = Run("update-herdrplugins.ps1");

        Succeeds(result);
        Assert.Contains("WARNING", result.Output, StringComparison.Ordinal);
        Assert.True(File.Exists(OldCopy));
        Assert.Contains("plugin install mine@new-market --scope user", Changes(Herdr));
    }

    [Fact]
    public void A_moved_marketplace_that_was_not_removed_is_followed_the_next_time()
    {
        MovedInHerdr();
        Assert.Equal(1, Run("update-herdrplugins.ps1", fails: "plugin marketplace remove").Exit);
        Assert.True(File.Exists(OldCopy));
        File.Delete(Log);

        Succeeds(Run("update-herdrplugins.ps1"));

        Assert.Contains("plugin disable quiet@new-market", Changes(Herdr));
        Assert.Empty(Directory.GetFiles(Path.Combine(Herdr, "plugins")));
    }

    [Theory]
    [InlineData("https://EXAMPLE.invalid/new.git ", "https://example.invalid/new.git")]
    [InlineData("https://example.invalid/new.git", "https://example.invalid/new")]
    [InlineData("https://example.invalid/new/", "https://example.invalid/new.git")]
    [InlineData(null, "https://example.invalid/new.git")]
    public void A_marketplace_that_did_not_move_is_only_updated(string? registered, string listed)
    {
        File.WriteAllText(ListPath, List.Replace("SOURCE", listed, StringComparison.Ordinal));
        Marketplaces(Herdr, ("new-market", registered), ("other-market", "https://example.invalid/other.git"));
        Plugins(Herdr, ("alpha@new-market", "user", true, null), ("beta@other-market", "user", true, null));

        Succeeds(Run("update-herdrplugins.ps1", check: true));
        Succeeds(Run("update-herdrplugins.ps1"));

        Assert.Equal(
            ["plugin marketplace update new-market", "plugin marketplace update other-market", "plugin update alpha@new-market", "plugin update beta@other-market"],
            Changes(Herdr));
    }

    [Fact]
    public void A_moved_marketplace_that_was_not_added_is_added_with_its_plugins_the_next_time()
    {
        MovedInHerdr();

        var failed = Run("update-herdrplugins.ps1", fails: "plugin marketplace add");

        Assert.Equal(1, failed.Exit);
        Assert.Contains("new-market", failed.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(Changes(Herdr), change => change.StartsWith("plugin install", StringComparison.Ordinal));
        File.Delete(Log);

        var check = Run("update-herdrplugins.ps1", check: true);
        Assert.Equal(1, check.Exit);
        Assert.Contains("marketplace new-market", check.Output, StringComparison.Ordinal);

        Succeeds(Run("update-herdrplugins.ps1"));
        Assert.Equal(
            [
                $"plugin marketplace add {Source}",
                "plugin install mine@new-market --scope user",
                "plugin install quiet@new-market --scope user",
                "plugin disable quiet@new-market",
                "plugin marketplace update other-market",
                "plugin install alpha@new-market --scope user",
                "plugin update beta@other-market",
            ],
            Changes(Herdr));

        FollowedInHerdr(quietEnabled: false);
        Succeeds(Run("update-herdrplugins.ps1", check: true));
    }

    [Fact]
    public void A_plugin_that_came_back_on_is_still_switched_off_the_next_time()
    {
        MovedInHerdr();
        var failed = Run("update-herdrplugins.ps1", fails: "plugin disable");
        Assert.Equal(1, failed.Exit);
        Assert.Contains(Unwrapped($"run this step again, or delete {Unfinished} to leave those plugins out"), Unwrapped(failed.Output), StringComparison.Ordinal);
        FollowedInHerdr(quietEnabled: true);
        File.Delete(Log);

        Assert.Equal(1, Run("update-herdrplugins.ps1", check: true).Exit);
        Succeeds(Run("update-herdrplugins.ps1"));

        Assert.Equal(["plugin disable quiet@new-market"], Changes(Herdr).Where(change => change.Contains("quiet", StringComparison.Ordinal)));
        Assert.False(File.Exists(Unfinished));
    }

    [Fact]
    public void A_moved_marketplace_whose_new_source_is_out_of_reach_is_left_as_it_is()
    {
        MovedInHerdr();
        Directory.Delete(Path.Combine(Source, ".git"), recursive: true);

        var result = Run("update-herdrplugins.ps1");

        Assert.Equal(1, result.Exit);
        Assert.Contains("new-market", result.Output, StringComparison.Ordinal);
        Assert.Equal(["plugin marketplace update other-market", "plugin update beta@other-market"], Changes(Herdr));
        Assert.False(File.Exists(Unfinished));
    }

    // ---- A renamed marketplace -------------------------------------------------------------------

    [Fact]
    public void A_marketplace_under_an_earlier_name_is_replaced_and_its_plugins_come_along()
    {
        Git("init", "--quiet", Source);
        File.WriteAllText(Path.Combine(Own, "marketplaces.json"), """[ { "name": "old-market" }, { "name": "other-market" } ]""");
        Plugins(Own, ("alpha@old-market", "user", true, null), ("gamma@old-market", "user", false, null), ("beta@other-market", "user", true, null));
        var copies = Path.Combine(Own, "plugins", "cache", "old-market");
        Directory.CreateDirectory(copies);

        Assert.Equal(1, Run("update-renamedmarketplaces.ps1", check: true).Exit);
        Assert.Empty(Changes(Own));

        Succeeds(Run("update-renamedmarketplaces.ps1"));

        Assert.Equal(
            [
                "plugin marketplace remove old-market",
                $"plugin marketplace add {Source}",
                "plugin uninstall alpha@old-market --scope user",
                "plugin install alpha@new-market --scope user",
                "plugin uninstall gamma@old-market --scope user",
                "plugin install gamma@new-market --scope user",
                "plugin disable gamma@new-market",
            ],
            Changes(Own));
        Assert.Empty(Changes(Herdr));
        Assert.False(Directory.Exists(copies));
    }

    [Fact]
    public void A_run_that_failed_halfway_still_brings_the_plugins_over_the_next_time()
    {
        Git("init", "--quiet", Source);
        File.WriteAllText(Path.Combine(Own, "marketplaces.json"), """[ { "name": "old-market" } ]""");
        Plugins(Own, ("alpha@old-market", "user", true, null), ("gamma@old-market", "user", false, null));

        Assert.Equal(1, Run("update-renamedmarketplaces.ps1", fails: "plugin install").Exit);

        // Claude forgot the old name and its plugins with it.
        File.WriteAllText(Path.Combine(Own, "marketplaces.json"), """[ { "name": "new-market" } ]""");
        File.Delete(Path.Combine(Own, "plugins.json"));
        File.Delete(Log);

        Assert.Equal(1, Run("update-renamedmarketplaces.ps1", check: true).Exit);
        Succeeds(Run("update-renamedmarketplaces.ps1"));
        Assert.Equal(["plugin install alpha@new-market --scope user", "plugin install gamma@new-market --scope user", "plugin disable gamma@new-market"], Changes(Own));
        Succeeds(Run("update-renamedmarketplaces.ps1", check: true));
    }

    [Fact]
    public void A_plugin_an_earlier_run_brought_over_and_switched_off_is_done()
    {
        Git("init", "--quiet", Source);
        File.WriteAllText(Path.Combine(Own, "marketplaces.json"), """[ { "name": "new-market" } ]""");
        Plugins(Own, ("gamma@old-market", "user", false, null), ("gamma@new-market", "user", false, null));

        // Claude fails a disable of a plugin that is off already.
        Succeeds(Run("update-renamedmarketplaces.ps1", fails: "plugin disable"));
        Assert.Equal(["plugin uninstall gamma@old-market --scope user"], Changes(Own));
    }

    [Fact]
    public void A_marketplace_without_plugins_that_was_not_added_is_added_the_next_time()
    {
        Git("init", "--quiet", Source);
        File.WriteAllText(Path.Combine(Own, "marketplaces.json"), """[ { "name": "old-market" } ]""");
        File.WriteAllText(Claude, File.ReadAllText(Claude).Replace("exit /b 0", "if \"%~3\"==\"add\" exit /b 1\r\nexit /b 0", StringComparison.Ordinal));
        Assert.Equal(1, Run("update-renamedmarketplaces.ps1").Exit);

        File.WriteAllText(Claude, File.ReadAllText(Claude).Replace("if \"%~3\"==\"add\" exit /b 1", string.Empty, StringComparison.Ordinal));
        File.Delete(Path.Combine(Own, "marketplaces.json"));
        File.Delete(Log);

        Assert.Equal(1, Run("update-renamedmarketplaces.ps1", check: true).Exit);
        Succeeds(Run("update-renamedmarketplaces.ps1"));
        Assert.Equal([$"plugin marketplace add {Source}"], Changes(Own));
        Succeeds(Run("update-renamedmarketplaces.ps1", check: true));
    }

    [Fact]
    public void A_marketplace_whose_new_source_is_out_of_reach_is_left_as_it_is()
    {
        Directory.Delete(Source);
        File.WriteAllText(Path.Combine(Herdr, "marketplaces.json"), """[ { "name": "old-market" } ]""");

        Assert.Equal(1, Run("update-renamedmarketplaces.ps1").Exit);
        Assert.Empty(Changes(Herdr));
    }

    // ---- A project's second install --------------------------------------------------------------

    [Fact]
    public void A_second_install_in_a_project()
    {
        var project = _temp.Combine("projéct");
        var gone = _temp.Combine("removed", "worktree");
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(Own, "plugins.json"), JsonSerializer.Serialize(new object[]
        {
            new { id = "alpha@new-market", scope = "user", enabled = true },
            new { id = "alpha@new-market", scope = "project", enabled = true, projectPath = project },
            new { id = "alpha@new-market", scope = "local", enabled = true, projectPath = gone },
            new { id = "beta@other-market", scope = "project", enabled = true, projectPath = project },
            new { id = "gamma@new-market", scope = "user", enabled = false },
            new { id = "gamma@new-market", scope = "project", enabled = true, projectPath = project },
        }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));

        Assert.Equal(1, Run("remove-duplicateprojectplugins.ps1", check: true).Exit);
        Assert.Empty(Changes(Own));

        Succeeds(Run("remove-duplicateprojectplugins.ps1"));

        Assert.Equal(["plugin uninstall alpha@new-market --scope project", "plugin uninstall alpha@new-market --scope local"], Changes(Own));
        Assert.Contains(Calls(), call => call.EndsWith($@"{gone};plugin uninstall alpha@new-market --scope local", StringComparison.OrdinalIgnoreCase));
        Assert.True(Directory.Exists(project));
        Assert.False(Directory.Exists(_temp.Combine("removed")));
    }

    // ---- The programs that lock plugin files -----------------------------------------------------

    [Fact]
    public async Task Only_the_named_programs_and_those_of_the_tools_folder_are_closed()
    {
        var tools = _temp.Combine("tools");
        var mark = Guid.NewGuid().ToString("N")[..8];
        using var named = StartStandIn(_temp.Combine($"named-{mark}.exe"));
        using var tool = StartStandIn(Path.Combine(tools, $"tool-{mark}.exe"));
        using var other = StartStandIn(_temp.Combine($"other-{mark}.exe"));
        try
        {
            // Both parameters are always given: their defaults are this PC's real programs.
            Succeeds(Execute("stop-pluginprocesses.ps1", ["-Names", $"none-{mark},named-{mark}", "-ToolsFolder", tools]));

            await named.WaitForExitAsync(TestContext.Current.CancellationToken);
            await tool.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.False(other.HasExited);

            Succeeds(Execute("stop-pluginprocesses.ps1", ["-Names", $"named-{mark}", "-ToolsFolder", tools]));
        }
        finally
        {
            foreach (var process in new[] { named, tool, other })
            {
                if (!process.HasExited) process.Kill();
                process.WaitForExit();
            }
        }
    }

    // ---- Helpers ---------------------------------------------------------------------------------

    private void WriteThisPc(string[]? accounts = null, string plugins = "[]") =>
        File.WriteAllText(ThisPcPath, $$"""{ "herdr": { "accounts": {{JsonSerializer.Serialize(accounts ?? [Herdr])}} }, "plugins": {{plugins}} }""");

    private static void Installed(string folder, string id)
    {
        Directory.CreateDirectory(Path.Combine(folder, "plugins"));
        File.WriteAllText(Path.Combine(folder, "plugins", "installed_plugins.json"), $$"""{ "version": 2, "plugins": { "{{id}}": [ { "scope": "user", "version": "1.0.0" } ] } }""");
    }

    private static void Plugins(string folder, params (string Id, string Scope, bool Enabled, string? Copy)[] plugins) =>
        File.WriteAllText(
            Path.Combine(folder, "plugins.json"),
            JsonSerializer.Serialize(plugins.Select(plugin => new { id = plugin.Id, scope = plugin.Scope, enabled = plugin.Enabled, installPath = plugin.Copy })));

    /// <summary>herdr's account with what is on for herdr, alpha at version <paramref name="installed"/> and
    /// <paramref name="manifest"/> published at its source, or nothing there when null.</summary>
    private void AlphaInHerdr(string installed, string? manifest)
    {
        File.WriteAllText(ListPath, File.ReadAllText(ListPath).Replace("\"name\": \"alpha\",", "\"name\": \"alpha\", \"source\": \"owner/repo:plugins/alpha\",", StringComparison.Ordinal));
        File.WriteAllText(
            Path.Combine(Herdr, "plugins.json"),
            JsonSerializer.Serialize(new[] { "alpha@new-market", "beta@other-market" }.Select(id => new { id, scope = "user", enabled = true, version = installed })));
        if (manifest is null) return;

        var folder = Path.Combine(Manifests, "owner", "repo", "HEAD", "plugins", "alpha", ".claude-plugin");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "plugin.json"), manifest);
    }

    private void GitHubCli(string lines) =>
        File.WriteAllText(Gh, $"@echo off\n{lines}\n".ReplaceLineEndings("\r\n"));

    private string Account => Path.Combine(Herdr, ".claude.json");

    private void WriteServers() =>
        File.WriteAllText(ListPath, File.ReadAllText(ListPath).Replace("\"plugins\": [", $"\"mcpServers\": {Servers}, \"plugins\": [", StringComparison.Ordinal));

    /// <summary>herdr's account with each plugin that is on for herdr, so only the servers are left to do.</summary>
    private void PluginsOnForHerdr() =>
        Plugins(Herdr, ("alpha@new-market", "user", true, null), ("beta@other-market", "user", true, null));

    private string[] ServerChanges(string folder) =>
        [.. Changes(folder).Where(change => change.StartsWith("mcp ", StringComparison.Ordinal))];

    private static void Marketplaces(string folder, params (string Name, string? Url)[] marketplaces) =>
        File.WriteAllText(
            Path.Combine(folder, "marketplaces.json"),
            JsonSerializer.Serialize(marketplaces.Select(marketplace => new { name = marketplace.Name, source = "git", url = marketplace.Url })));

    /// <summary>Text without the line breaks PowerShell puts in an error it prints.</summary>
    private static string Unwrapped(string text) => string.Concat(text.Where(letter => !char.IsWhiteSpace(letter)));

    /// <summary>A file of a plugin's copy from the old source.</summary>
    private string OldCopy => Path.Combine(Herdr, "plugins", "cache", "new-market", "mine", "1.0.0", "plugin.json");

    private string Unfinished => Path.Combine(Herdr, "plugins", "moved-new-market.json");

    /// <summary>herdr's account with <c>new-market</c> registered from another source, one plugin of it the list
    /// has on and two it does not name. As the real one does, <c>claude</c> forgets them all on remove.</summary>
    private void MovedInHerdr()
    {
        Git("init", "--quiet", Source);
        Marketplaces(Herdr, ("new-market", OldSource), ("other-market", "https://example.invalid/other.git"));
        Plugins(
            Herdr,
            ("alpha@new-market", "user", true, null),
            ("mine@new-market", "user", true, null),
            ("quiet@new-market", "user", false, null),
            ("elsewhere@new-market", "project", true, null),
            ("beta@other-market", "user", true, null));

        Directory.CreateDirectory(Path.GetDirectoryName(OldCopy)!);
        File.WriteAllText(OldCopy, "{}");

        var after = Path.Combine(Herdr, "after remove");
        Directory.CreateDirectory(after);
        Marketplaces(after, ("other-market", "https://example.invalid/other.git"));
        Plugins(after, ("beta@other-market", "user", true, null));
    }

    /// <summary>What Claude lists once <see cref="MovedInHerdr"/> is followed, which the stand-in does not
    /// work out from the installs.</summary>
    private void FollowedInHerdr(bool quietEnabled)
    {
        Marketplaces(Herdr, ("new-market", Source), ("other-market", "https://example.invalid/other.git"));
        Plugins(
            Herdr,
            ("alpha@new-market", "user", true, null),
            ("mine@new-market", "user", true, null),
            ("quiet@new-market", "user", quietEnabled, null),
            ("beta@other-market", "user", true, null));
    }

    private static IEnumerable<string?> Strings(JsonNode? array) => array!.AsArray().Select(node => (string?)node);

    private string[] Calls() => File.Exists(Log) ? File.ReadAllLines(Log) : [];

    /// <summary>What the script asked Claude to change under <paramref name="folder"/>, in order.</summary>
    private string[] Changes(string folder) =>
        [.. Calls()
            .Select(call => call.Split(';', 3))
            .Where(call => call[0] == folder && !call[2].EndsWith("--json", StringComparison.Ordinal))
            .Select(call => call[2].Replace("\"", string.Empty, StringComparison.Ordinal))];

    private (int Exit, string Output) Run(string script, bool check = false, string? fails = null, string shell = "powershell.exe", string? manifests = null)
    {
        List<string> arguments = ["-ThisPcPath", ThisPcPath];
        if (script is not "remove-duplicateprojectplugins.ps1") arguments.AddRange(["-ConfigPath", ListPath]);
        if (script is not "merge-claudepermissions.ps1") arguments.AddRange(["-Claude", Claude]);
        // Always given: the defaults are the network and this PC's own GitHub CLI.
        if (script is "update-herdrplugins.ps1") arguments.AddRange(["-Manifests", manifests ?? Manifests, "-Gh", Gh]);
        if (check) arguments.Add("-Check");

        return Execute(script, arguments, fails, shell);
    }

    private (int Exit, string Output) Execute(string script, IEnumerable<string> arguments, string? fails = null, string shell = "powershell.exe")
    {
        var start = new ProcessStartInfo(shell);
        foreach (var argument in (string[])["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", RepositoryRoot.File(".tools", "scripts", script), .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        // The person's own folders are out of reach even if a script fell back to a default.
        start.Environment["CLAUDE_CONFIG_DIR"] = Own;
        start.Environment["USERPROFILE"] = _temp.Path;
        start.Environment["LOCALAPPDATA"] = _temp.Path;
        start.Environment["APPDATA"] = _temp.Path;
        start.Environment["FAKE_CLAUDE_LOG"] = Log;
        start.Environment["FAKE_CLAUDE_FAILS"] = fails ?? string.Empty;

        return ScriptProcess.Finish(start);
    }

    private static void Succeeds((int Exit, string Output) result) =>
        Assert.True(result.Exit == 0, $"Exited {result.Exit}: {result.Output}");

    private static void Git(params string[] arguments)
    {
        var start = new ProcessStartInfo("git");
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        Succeeds(ScriptProcess.Finish(start));
    }

    /// <summary>A web address on this PC alone that answers each request with <paramref name="body"/>, saying it is
    /// <paramref name="length"/> bytes long, and keeps the connection open until it is disposed.</summary>
    private sealed class Site : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly List<TcpClient> _clients = [];

        public Site(string body, int length)
        {
            _listener.Start();
            _ = AnswerAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: {length}\r\n\r\n{body}"));
        }

        public string Address => $"http://{_listener.LocalEndpoint}";

        public void Dispose()
        {
            _listener.Stop();
            lock (_clients) _clients.ForEach(client => client.Dispose());
        }

        private async Task AnswerAsync(byte[] answer)
        {
            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync();
                    lock (_clients) _clients.Add(client);
                    var stream = client.GetStream();
                    _ = await stream.ReadAsync(new byte[4096]);
                    await stream.WriteAsync(answer);
                }
            }
            catch (Exception error) when (error is SocketException or ObjectDisposedException or IOException)
            {
                // Disposed.
            }
        }
    }

    /// <summary>A harmless program that runs for a minute, under a name and in a folder of the test's own.</summary>
    private static Process StartStandIn(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), path);

        return Process.Start(new ProcessStartInfo(path, "-n 60 127.0.0.1") { CreateNoWindow = true, RedirectStandardOutput = true })!;
    }

    private static void RequirePwsh()
    {
        try
        {
            Succeeds(ScriptProcess.Finish(new ProcessStartInfo("pwsh", "-NoProfile -Command exit")));
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.Skip("PowerShell 7 (pwsh) is not installed.");
        }
    }
}
