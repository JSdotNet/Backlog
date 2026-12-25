using System.Text.Json.Nodes;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// This PC's own on-or-off choices read against the list, and one taken out so the entry follows the
/// list again (.devbook/domain/dev-pc-management/features.md#settings).
/// </summary>
public sealed class DevToolEnabledOverrideTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TemporaryDirectory _temp = new("devpcs-overrides");

    private DevToolConfigurationPaths Paths => new(_temp.Combine("ai-tools.json"), _temp.Combine("this-pc.json"));

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("true", "false", true, false)]
    [InlineData("false", "true", false, true)]
    [InlineData("true", "true", true, true)]
    [InlineData("false", "false", false, false)]
    [InlineData("""[ "claude" ]""", "false", true, false)]
    [InlineData("""[ "claude" ]""", "true", true, true)]
    public async Task A_choice_is_listed_with_what_the_list_and_this_pc_say(string inList, string here, bool onInList, bool onHere)
    {
        List($$"""{ "plugins": [ { "name": "qa", "enabled": {{inList}} } ] }""");
        Choices($$"""{ "plugins": [ { "name": "qa", "enabled": {{here}} } ] }""");

        var overrides = await DevToolConfiguration.ReadEnabledOverridesAsync(Paths, Ct);

        Assert.Equal([new DevToolEnabledOverride("plugin:qa", "qa", onInList, onHere)], overrides);
    }

    [Fact]
    public async Task Every_kind_is_listed_by_its_name_in_the_list()
    {
        List("""
            {
              "plugins": [ { "name": "qa", "enabled": true } ],
              "mcpServers": [ { "packageId": "Owner.Mcp", "name": "owner", "enabled": true }, { "name": "aspire", "command": "aspire", "enabled": true } ],
              "applications": [ { "id": "Git.Git", "name": "Git", "enabled": true } ],
              "cliTools": [ { "name": "gh", "enabled": true } ]
            }
            """);
        Choices("""
            {
              "cliTools": [ { "name": "gh", "enabled": false } ],
              "applications": [ { "id": "git.git", "enabled": false } ],
              "mcpServers": [ { "name": "aspire", "enabled": false }, { "packageId": "Owner.Mcp", "enabled": false } ],
              "plugins": [ { "name": "qa", "enabled": false } ]
            }
            """);

        var overrides = await DevToolConfiguration.ReadEnabledOverridesAsync(Paths, Ct);

        Assert.Equal(
            [("plugin:qa", "qa"), ("mcp:Owner.Mcp", "owner"), ("mcp:aspire", "aspire"), ("app:Git.Git", "Git"), ("cli:gh", "gh")],
            overrides.Select(entry => (entry.Key, entry.Name)));
    }

    [Theory]
    [InlineData("""{ "plugins": [ { "name": "gone", "enabled": false } ] }""")]
    [InlineData("""{ "plugins": [ { "name": "qa", "acknowledged": true } ] }""")]
    [InlineData("""{ "claude": { "marketplaces": [ { "name": "market", "enabled": false } ] } }""")]
    public async Task Anything_but_a_choice_for_an_entry_in_the_list_is_not_listed(string choices)
    {
        List("""{ "claude": { "marketplaces": [ { "name": "market", "source": "o/r" } ] }, "plugins": [ { "name": "qa", "enabled": true }, { "name": "devbook", "enabled": true } ] }""");
        Choices(choices);
        Assert.Empty(await DevToolConfiguration.ReadEnabledOverridesAsync(Paths, Ct));

        // The same file with one real choice beside it lists that one, so the empty answer above is a choice.
        await DevToolConfiguration.WriteEnabledOverrideAsync(Paths, "plugin:devbook", enabled: false, Ct);

        Assert.Equal("plugin:devbook", Assert.Single(await DevToolConfiguration.ReadEnabledOverridesAsync(Paths, Ct)).Key);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Without_a_list_or_choices_nothing_is_listed(bool list, bool choices)
    {
        if (list) List("""{ "plugins": [ { "name": "qa", "enabled": true } ] }""");
        if (choices) Choices("""{ "plugins": [ { "name": "qa", "enabled": false } ] }""");

        Assert.Empty(await DevToolConfiguration.ReadEnabledOverridesAsync(Paths, Ct));
    }

    [Fact]
    public async Task Following_the_list_takes_the_choice_out_and_leaves_the_rest_of_the_file()
    {
        List("""{ "plugins": [ { "name": "qa", "enabled": true }, { "name": "devbook", "enabled": true } ] }""");
        Choices("""
            {
              "herdr": { "accounts": [ "C:\\accounts\\one" ] },
              "plugins": [ { "name": "qa", "enabled": false }, { "name": "devbook", "enabled": false } ]
            }
            """);

        await DevToolConfiguration.FollowListAsync(Paths, "plugin:qa", Ct);

        AssertChoices("""
            {
              "herdr": { "accounts": [ "C:\\accounts\\one" ] },
              "plugins": [ { "name": "devbook", "enabled": false } ]
            }
            """);
    }

    [Fact]
    public async Task Following_the_list_keeps_done_here()
    {
        List("""{ "applications": [ { "id": "signed-in", "enabled": true } ] }""");
        Choices("""{ "applications": [ { "id": "signed-in", "enabled": false, "acknowledged": true } ] }""");

        await DevToolConfiguration.FollowListAsync(Paths, "app:signed-in", Ct);

        AssertChoices("""{ "applications": [ { "id": "signed-in", "acknowledged": true } ] }""");
    }

    /// <summary>An older choice may name a server by its name where the list's entry is keyed on its package.</summary>
    [Fact]
    public async Task Following_the_list_finds_a_choice_kept_under_a_servers_other_name()
    {
        List("""{ "mcpServers": [ { "packageId": "Owner.Mcp", "name": "owner", "enabled": true } ] }""");
        Choices("""{ "mcpServers": [ { "name": "owner", "enabled": false } ] }""");
        var listed = await DevToolConfiguration.ReadEnabledOverridesAsync(Paths, Ct);

        await DevToolConfiguration.FollowListAsync(Paths, "mcp:Owner.Mcp", Ct);

        Assert.Equal("mcp:Owner.Mcp", Assert.Single(listed).Key);
        AssertChoices("""{ "mcpServers": [] }""");
    }

    [Fact]
    public async Task A_later_change_to_the_list_is_read_back_once_the_entry_follows_it()
    {
        List("""{ "plugins": [ { "name": "qa", "enabled": true } ] }""");
        Choices("""{ "plugins": [ { "name": "qa", "enabled": true } ] }""");
        await DevToolConfiguration.FollowListAsync(Paths, "plugin:qa", Ct);

        List("""{ "plugins": [ { "name": "qa", "enabled": false } ] }""");

        var read = await DevToolConfiguration.ReadAsync(Paths, Ct);
        Assert.False(DevToolConfiguration.IsEnabled(DevToolConfiguration.EntryOf(read.Root, "plugin:qa")));
    }

    private void List(string json) => File.WriteAllText(Paths.CatalogPath, json);

    private void Choices(string json) => File.WriteAllText(Paths.PcConfigPath, json);

    private void AssertChoices(string expected) =>
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(File.ReadAllText(Paths.PcConfigPath))),
            File.ReadAllText(Paths.PcConfigPath));
}
