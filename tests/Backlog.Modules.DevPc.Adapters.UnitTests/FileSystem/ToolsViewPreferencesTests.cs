using System.Text.Json.Nodes;

using Backlog.Modules.DevPc.Adapters.FileSystem;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.FileSystem;

/// <summary>
/// The tools pane's tab and host filter, kept in Dev PC Management's own settings file on this
/// machine (.devbook/domain/dev-pc-management/requirements.md#requirement-the-tab-and-the-host-filter-are-remembered-on-this-machine).
/// </summary>
public sealed class ToolsViewPreferencesTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-tools-view-preferences");

    private string SettingsPath => _temp.Combine("DevPCs", "settings.json");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void The_tab_and_the_host_filter_survive_a_new_instance_on_the_same_file()
    {
        var first = new ToolsViewPreferences(SettingsPath);
        first.SetTab("mcp-servers");
        first.SetHostFilter("claude");

        var second = new ToolsViewPreferences(SettingsPath);

        Assert.Equal(("mcp-servers", "claude"), (second.Tab, second.HostFilter));
        var pane = JsonNode.Parse(File.ReadAllText(SettingsPath))?["pane"];
        Assert.Equal(("mcp-servers", "claude"), (pane?["tab"]?.GetValue<string>(), pane?["hostFilter"]?.GetValue<string>()));
    }

    [Fact]
    public void A_file_with_nothing_chosen_yet_reads_as_no_choice()
    {
        var preferences = new ToolsViewPreferences(SettingsPath);

        Assert.Null(preferences.Tab);
        Assert.Null(preferences.HostFilter);
    }

    /// <summary>The file is the Dev PC app's settings file, so what else it holds stays.</summary>
    [Fact]
    public void A_choice_keeps_what_else_the_file_holds()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, """{ "herdr": { "accounts": ["D:/herdr/work"] } }""");

        new ToolsViewPreferences(SettingsPath).SetTab("plugins");

        var root = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        Assert.Equal("D:/herdr/work", root["herdr"]?["accounts"]?[0]?.GetValue<string>());
        Assert.Equal("plugins", root["pane"]?["tab"]?.GetValue<string>());
    }

    /// <summary>A file this adapter cannot read as JSON — a comment, a trailing comma, a hand
    /// edit half done — is the person's: a choice is kept for this run and the file is left as
    /// it was, never rewritten as the pane's choices alone.</summary>
    [Theory]
    [InlineData("{ \"herdr\": { \"accounts\": [\"D:/herdr/work\"] }, }")]
    [InlineData("// mine\n{ \"herdr\": {} }")]
    [InlineData("{ not json")]
    public void A_file_it_cannot_read_is_left_byte_for_byte_and_the_choice_is_kept_for_this_run(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, content);
        var before = File.ReadAllBytes(SettingsPath);

        var preferences = new ToolsViewPreferences(SettingsPath);
        preferences.SetTab("plugins");

        Assert.Equal(before, File.ReadAllBytes(SettingsPath));
        Assert.Equal("plugins", preferences.Tab);
    }

    [Fact]
    public void A_locked_file_is_left_as_it_is_and_the_choice_is_kept_for_this_run()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, """{ "herdr": {} }""");
        var preferences = new ToolsViewPreferences(SettingsPath);

        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            preferences.SetHostFilter("claude");
        }

        Assert.Equal("""{ "herdr": {} }""", File.ReadAllText(SettingsPath));
        Assert.Equal("claude", preferences.HostFilter);
    }

    [Fact]
    public void Without_a_file_the_choices_are_held_for_the_life_of_the_instance()
    {
        var preferences = new ToolsViewPreferences(settingsPath: null);
        preferences.SetTab("checklist");
        preferences.SetHostFilter("copilot");

        Assert.Equal(("checklist", "copilot"), (preferences.Tab, preferences.HostFilter));
        Assert.Null(new ToolsViewPreferences(settingsPath: null).Tab);
    }
}
