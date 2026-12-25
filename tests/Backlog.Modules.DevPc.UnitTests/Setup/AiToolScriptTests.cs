using System.Diagnostics;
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

    private readonly TemporaryDirectory _temp = new("devpcs-ai-scripts");

    public AiToolScriptTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The setup scripts are Windows-only.");

        Directory.CreateDirectory(Own);
        Directory.CreateDirectory(Herdr);
        Directory.CreateDirectory(Source);
        File.WriteAllText(ListPath, List.Replace("SOURCE", Source.Replace(@"\", @"\\", StringComparison.Ordinal), StringComparison.Ordinal));
        WriteThisPc();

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

    private (int Exit, string Output) Run(string script, bool check = false, string? fails = null)
    {
        List<string> arguments = ["-ThisPcPath", ThisPcPath];
        if (script is not "remove-duplicateprojectplugins.ps1") arguments.AddRange(["-ConfigPath", ListPath]);
        if (script is not "merge-claudepermissions.ps1") arguments.AddRange(["-Claude", Claude]);
        if (check) arguments.Add("-Check");

        return Execute(script, arguments, fails);
    }

    private (int Exit, string Output) Execute(string script, IEnumerable<string> arguments, string? fails = null)
    {
        var start = new ProcessStartInfo("powershell.exe");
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

        return Finish(start);
    }

    private static (int Exit, string Output) Finish(ProcessStartInfo start)
    {
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.CreateNoWindow = true;

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, output + error.GetAwaiter().GetResult());
    }

    private static void Succeeds((int Exit, string Output) result) =>
        Assert.True(result.Exit == 0, $"Exited {result.Exit}: {result.Output}");

    private static void Git(params string[] arguments)
    {
        var start = new ProcessStartInfo("git");
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        Succeeds(Finish(start));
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
            Succeeds(Finish(new ProcessStartInfo("pwsh", "-NoProfile -Command exit")));
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.Skip("PowerShell 7 (pwsh) is not installed.");
        }
    }
}
