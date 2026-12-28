using System.Text.Json.Nodes;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The maintained tool list's fields read one at a time: <c>enabled</c> as yes, no or a list of
/// hosts, the format number, the secret rule, a row's setup fields, Claude's rules, a
/// marketplace's earlier names, command-line tools, a script's folder and herdr's accounts.
/// </summary>
public sealed class DevToolListFieldsTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-tool-fields-tests");

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static JsonNode Parse(string json) => JsonNode.Parse(json)!;

    private static JsonNode ServerWithArgs(string args) =>
        Parse($$"""{ "mcpServers": [ { "name": "a", "args": {{args}} } ] }""");

    private const DevToolHosts AllThree = DevToolHosts.Copilot | DevToolHosts.Claude | DevToolHosts.Herdr;

    [Theory]
    [InlineData("""{ "enabled": true }""", AllThree)]
    [InlineData("""{ "enabled": false }""", DevToolHosts.None)]
    [InlineData("""{ }""", DevToolHosts.None)]
    [InlineData("""{ "enabled": ["claude"] }""", DevToolHosts.Claude)]
    [InlineData("""{ "enabled": ["copilot", "herdr"] }""", DevToolHosts.Copilot | DevToolHosts.Herdr)]
    [InlineData("""{ "enabled": [] }""", DevToolHosts.None)]
    [InlineData("""{ "enabled": "yes" }""", DevToolHosts.None)]
    public void Enabled_is_yes_no_or_the_hosts_it_names(string row, DevToolHosts expected) =>
        Assert.Equal(expected, DevToolConfiguration.EnabledHosts(Parse(row), AllThree));

    [Fact]
    public void A_named_host_the_row_is_not_for_stays_off() =>
        Assert.Equal(DevToolHosts.None, DevToolConfiguration.EnabledHosts(Parse("""{ "enabled": ["herdr"] }"""), DevToolHosts.Claude));

    [Theory]
    [InlineData("""{ "enabled": ["claude"] }""", true)]
    [InlineData("""{ "enabled": ["nobody"] }""", false)]
    [InlineData("""{ "enabled": true }""", true)]
    [InlineData("""{ "enabled": false }""", false)]
    [InlineData("""{ "enabled": ["herdr"] }""", false)]
    [InlineData("""{ "hosts": ["herdr"], "enabled": ["herdr"] }""", true)]
    public void A_row_is_on_when_it_is_on_for_some_host(string row, bool expected) =>
        Assert.Equal(expected, DevToolConfiguration.IsEnabled(Parse(row)));

    [Fact]
    public void Herdr_is_a_host_name() =>
        Assert.Equal(DevToolHosts.Herdr | DevToolHosts.Claude, DevToolOutput.ParseHostNames(["herdr", "claude"]));

    [Fact]
    public void A_list_without_a_format_is_format_one_and_is_read()
    {
        var root = Parse("""{ "plugins": [] }""");

        Assert.Equal(1, DevToolListFormat.Of(root));
        Assert.Null(DevToolListFormat.Refusal(root));
    }

    [Theory]
    [InlineData("""{ "format": "3" }""")]
    [InlineData("""{ "format": 3.0 }""")]
    public void A_newer_format_written_as_text_or_a_decimal_is_refused_too(string list) =>
        Assert.Contains("format 3", DevToolListFormat.Refusal(Parse(list)), StringComparison.Ordinal);

    [Fact]
    public void A_list_at_the_current_format_is_read() =>
        Assert.Null(DevToolListFormat.Refusal(Parse($$"""{ "format": {{DevToolListFormat.Current}} }""")));

    [Fact]
    public void A_newer_format_is_refused_naming_both_numbers()
    {
        var refusal = DevToolListFormat.Refusal(Parse("""{ "format": 7 }"""));

        Assert.Equal($"This tool list is format 7, and this app reads up to format {DevToolListFormat.Current}. Update the app to read it.", refusal);
    }

    [Theory]
    [InlineData("""{ "mcpServers": [ { "name": "a", "headers": { "Authorization": "Bearer abc" } } ] }""", "mcpServers[1].headers.Authorization")]
    [InlineData("""{ "mcpServers": [ { "name": "a", "env": { "API_TOKEN": "abc123" } } ] }""", "mcpServers[1].env.API_TOKEN")]
    [InlineData("""{ "plugins": [ { "name": "a", "source": "https://user:pw@example.com/repo" } ] }""", "plugins[1].source")]
    [InlineData("""{ "cliTools": [ { "name": "a", "command": "ghp_abcdefghijklmnop" } ] }""", "cliTools[1].command")]
    public void A_secret_anywhere_in_a_list_is_found_by_its_path(string list, string path) =>
        Assert.Contains(path, DevToolListSecrets.Find(Parse(list)));

    [Theory]
    [InlineData("""{ "mcpServers": [ { "name": "a", "headers": { "Authorization": "Bearer ${API_TOKEN}" } } ] }""")]
    [InlineData("""{ "mcpServers": [ { "name": "a", "env": { "API_TOKEN": "%API_TOKEN%" } } ] }""")]
    [InlineData("""{ "plugins": [ { "name": "a", "source": "Owner/Repo" } ] }""")]
    public void A_reference_to_a_secret_is_not_a_secret(string list) =>
        Assert.Empty(DevToolListSecrets.Find(Parse(list)));

    [Theory]
    [InlineData("""["--header", "Authorization: Bearer made-up"]""", 2)]
    [InlineData("""["-H", "X-Api-Key: made-up"]""", 2)]
    [InlineData("""["--header=Authorization: Bearer made-up"]""", 1)]
    [InlineData("""["run", "-e", "API_KEY=made-up"]""", 3)]
    [InlineData("""["run", "--env", "API_KEY=made-up"]""", 3)]
    [InlineData("""["run", "--env=API_KEY=made-up"]""", 2)]
    [InlineData("""["run", "-epwd=made-up"]""", 2)]
    [InlineData("""["https://someone:made-up@example.test/mcp"]""", 1)]
    [InlineData("""["--url", "https://example.test/mcp?api_key=made-up"]""", 2)]
    [InlineData("""["--url=https://someone:made-up@example.test/mcp"]""", 1)]
    public void A_credential_written_out_in_an_argument_is_found_at_that_argument(string args, int argument) =>
        Assert.Equal([$"mcpServers[1].args[{argument}]"], DevToolListSecrets.Find(ServerWithArgs(args)));

    [Theory]
    [InlineData("""["--header", "Authorization: Bearer ${API_TOKEN}"]""")]
    [InlineData("""["-H", "X-Api-Key: %API_KEY%"]""")]
    [InlineData("""["--header=Authorization:${AUTH_HEADER}"]""")]
    [InlineData("""["run", "-e", "API_KEY=${API_KEY}"]""")]
    [InlineData("""["run", "-e", "API_KEY"]""")]
    [InlineData("""["run", "--env", "API_KEY=${API_KEY}"]""")]
    [InlineData("""["run", "--env=API_KEY=${API_KEY}"]""")]
    [InlineData("""["run", "-epwd=${API_PASSWORD}"]""")]
    [InlineData("""["https://${API_USER}:${API_PASSWORD}@example.test/mcp"]""")]
    [InlineData("""["https://someone:${API_PASSWORD}@example.test/mcp"]""")]
    [InlineData("""["--url", "https://example.test/mcp?api_key=${API_KEY}"]""")]
    [InlineData("""["--url=https://someone:${API_PASSWORD}@example.test/mcp"]""")]
    public void A_reference_to_a_credential_in_an_argument_is_not_a_secret(string args) =>
        Assert.Empty(DevToolListSecrets.Find(ServerWithArgs(args)));

    [Theory]
    [InlineData("""["--header", "Accept: application/json"]""")]
    [InlineData("""["run", "-e", "LOG_LEVEL=debug"]""")]
    [InlineData("""["-e", "const key = 1"]""")]
    [InlineData("""["-h", "auth:8080"]""")]
    [InlineData("""["git+ssh://git@example.test/owner/repo.git"]""")]
    public void An_argument_that_carries_no_credential_is_not_a_secret(string args) =>
        Assert.Empty(DevToolListSecrets.Find(ServerWithArgs(args)));

    [Fact]
    public void A_refused_argument_is_named_by_its_path_and_never_by_its_value()
    {
        var refusal = DevToolListSecrets.Refusal(ServerWithArgs("""["--header", "Authorization: Bearer plain-value-1"]"""), "read");

        Assert.NotNull(refusal);
        Assert.Contains("mcpServers[1].args[2]", refusal, StringComparison.Ordinal);
        Assert.DoesNotContain("plain-value-1", refusal, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "mcpServers": [ { "name": "a", "env": { "GIT_AUTHOR_NAME": "Someone" } } ] }""")]
    [InlineData("""{ "mcpServers": [ { "name": "a", "args": ["--keyvault-name", "vault-one"] } ] }""")]
    [InlineData("""{ "mcpServers": [ { "name": "a", "args": ["--authority", "https://login.example.test/tenant"] } ] }""")]
    public void A_name_that_only_contains_a_credential_word_is_not_a_credential(string list) =>
        Assert.Empty(DevToolListSecrets.Find(Parse(list)));

    [Theory]
    [InlineData("x-api-key")]
    [InlineData("Authorization")]
    [InlineData("apikey")]
    [InlineData("accessToken")]
    [InlineData("DB_PASSWORD")]
    public void A_name_with_a_credential_word_is_a_credential(string name) =>
        Assert.True(DevToolListSecrets.IsCredentialName(name));

    [Fact]
    public void A_refusal_names_the_path_and_never_the_value()
    {
        var refusal = DevToolListSecrets.Refusal(Parse("""{ "mcpServers": [ { "name": "a", "env": { "API_TOKEN": "plain-value-1" } } ] }"""), "read");

        Assert.NotNull(refusal);
        Assert.Contains("mcpServers[1].env.API_TOKEN", refusal, StringComparison.Ordinal);
        Assert.DoesNotContain("plain-value-1", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_rows_setup_fields_are_read()
    {
        var step = DevToolConfiguration.ReadSetupStep(Parse("""
            { "needs": ["cli:one", " "], "needsAdmin": true, "needsRestart": true,
              "script": "setup/one.ps1", "check": "one --version", "guideHeading": "One" }
            """));

        Assert.NotNull(step);
        Assert.Equal(["cli:one"], step.Needs);
        Assert.True(step.NeedsAdmin);
        Assert.True(step.NeedsRestart);
        Assert.Equal("setup/one.ps1", step.Script);
        Assert.Equal("one --version", step.Check!.Command);
        Assert.Equal("One", step.GuideHeading);
    }

    [Fact]
    public void A_check_written_as_a_command_object_keeps_its_arguments()
    {
        var step = DevToolConfiguration.ReadSetupStep(Parse("""{ "check": { "command": "one", "args": ["--version"] } }"""));

        Assert.Equal("one", step!.Check!.Command);
        Assert.Equal(["--version"], step.Check.Args);
    }

    [Fact]
    public void A_row_that_says_nothing_about_setup_has_no_setup_step() =>
        Assert.Null(DevToolConfiguration.ReadSetupStep(Parse("""{ "name": "plain", "enabled": true }""")));

    [Fact]
    public void Claudes_allow_and_deny_rules_are_read_in_order()
    {
        var permissions = DevToolConfiguration.ReadClaudePermissions(Parse("""
            { "claudePermissions": { "allow": ["Read", "Bash(one:*)"], "deny": ["Bash(rm:*)"] } }
            """));

        Assert.Equal(["Read", "Bash(one:*)"], permissions!.Allow);
        Assert.Equal(["Bash(rm:*)"], permissions.Deny);
    }

    [Fact]
    public void Empty_claude_rules_are_none() =>
        Assert.Null(DevToolConfiguration.ReadClaudePermissions(Parse("""{ "claudePermissions": { "allow": [], "deny": [] } }""")));

    [Fact]
    public void A_marketplaces_earlier_names_are_read() =>
        Assert.Equal(["old-one", "older-one"], DevToolConfiguration.ReadPreviousNames(Parse("""{ "previousNames": ["old-one", "", "older-one"] }""")));

    [Fact]
    public void Command_line_tools_are_read_skipping_a_row_with_no_name()
    {
        var tools = DevToolConfiguration.ReadCliTools(Parse("""
            { "cliTools": [
                { "name": "one", "npmPackage": "@owner/one", "enabled": true },
                { "npmPackage": "@owner/nameless", "enabled": true },
                { "name": "two", "command": "two", "updateArgs": ["update"], "installScript": "two.ps1", "enabled": ["claude"] }
            ] }
            """));

        Assert.Equal(["one", "two"], tools.Select(tool => tool.Name));
        Assert.Equal("@owner/one", tools[0].NpmPackage);
        Assert.Equal(["update"], tools[1].UpdateArgs);
        Assert.True(tools[1].Enabled);
    }

    [Theory]
    [InlineData("setup/one.ps1", true)]
    [InlineData("one.ps1", true)]
    [InlineData("../one.ps1", false)]
    [InlineData("setup/../../one.ps1", false)]
    [InlineData("C:/one.ps1", false)]
    [InlineData("", false)]
    public void A_script_resolves_only_inside_the_lists_scripts_folder(string script, bool resolves)
    {
        var paths = DevToolConfigurationPaths.FromStorageRoot(_temp.Path, TestMachine.DevPc);

        var resolved = DevToolConfiguration.ResolveScript(paths, script);

        Assert.Equal(resolves, resolved is not null);
        if (resolved is not null)
        {
            Assert.StartsWith(Path.GetFullPath(paths.ScriptsFolder), resolved, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void A_list_whose_script_leaves_its_folder_is_refused() =>
        Assert.Contains("../escape.ps1", DevToolConfiguration.ListRefusal(Parse("""{ "plugins": [ { "name": "a", "script": "../escape.ps1" } ] }"""), "read"), StringComparison.Ordinal);

    [Fact]
    public async Task Herdrs_account_folders_round_trip_through_this_pcs_file()
    {
        var paths = DevToolConfigurationPaths.FromStorageRoot(_temp.Path, TestMachine.DevPc);
        Directory.CreateDirectory(Path.GetDirectoryName(paths.PcConfigPath)!);
        await File.WriteAllTextAsync(paths.PcConfigPath, """{ "kept": 1 }""", Ct);

        await DevToolConfiguration.WriteHerdrAccountsAsync(paths, [@"D:\herdr\one", @"D:\herdr\two"], Ct);

        Assert.Equal([@"D:\herdr\one", @"D:\herdr\two"], await DevToolConfiguration.ReadHerdrAccountsAsync(paths, Ct));
        Assert.Equal(1, JsonNode.Parse(await File.ReadAllTextAsync(paths.PcConfigPath, Ct))!["kept"]!.GetValue<int>());
    }

    [Fact]
    public async Task Adding_a_command_line_tool_raises_an_older_lists_format()
    {
        var paths = DevToolConfigurationPaths.FromStorageRoot(_temp.Path, TestMachine.DevPc);
        Directory.CreateDirectory(Path.GetDirectoryName(paths.CatalogPath)!);
        await File.WriteAllTextAsync(paths.CatalogPath, """{ "plugins": [] }""", Ct);

        await DevToolConfiguration.AddToCatalogAsync(paths, new DevToolDraft(DevToolKind.CliTool, "one", "@owner/one"), Ct);

        Assert.Equal(DevToolListFormat.Current, DevToolListFormat.Of(JsonNode.Parse(await File.ReadAllTextAsync(paths.CatalogPath, Ct))));
    }

    [Fact]
    public void A_host_the_row_is_off_for_is_no_reason_to_install()
    {
        var row = new DevToolInfo("plugin:a", DevToolKind.Plugin, "a", "Owner/A", ConfiguredEnabled: true, Installed: false, "not installed", "1.0.0", "Missing")
        {
            Hosts = DevToolHosts.Copilot | DevToolHosts.Claude,
            EnabledOn = DevToolHosts.Claude,
            HostStates =
            [
                new DevToolHostState(DevToolHosts.Copilot, false, "not installed", "1.0.0", "Missing"),
                new DevToolHostState(DevToolHosts.Claude, true, "1.0.0", "1.0.0", "Current")
            ]
        };

        Assert.False(row.CanInstall);
        Assert.False(row.CanUpdate);
    }
}
