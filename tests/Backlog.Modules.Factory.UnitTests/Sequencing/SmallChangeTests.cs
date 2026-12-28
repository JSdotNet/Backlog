using System.Text.Json.Nodes;
using Backlog.Modules.Factory.Sequencing;

namespace Backlog.Modules.Factory.UnitTests.Sequencing;

/// <summary>Which change may pass Personal Validation into the default branch as a small one.</summary>
public sealed class SmallChangeTests
{
    private static JsonObject When(int files = 2, int lines = 40, params string[] paths) => new()
    {
        ["target"] = "default-branch",
        ["unlessSmall"] = new JsonObject
        {
            ["files"] = files,
            ["lines"] = lines,
            ["paths"] = new JsonArray([.. (paths.Length == 0 ? ["docs/**", "**/*.md"] : paths).Select(path => (JsonNode)path)]),
        },
    };

    private static GateFacts Facts(ChangeSize? size, string? target = "main", string? main = "main") => new(target, main, size?.Paths) { Size = size };

    [Theory]
    [InlineData(40, true, "docs/a.md", "README.md")]
    [InlineData(41, false, "docs/a.md")]
    [InlineData(1, false, "docs/a.md", "docs/b.md", "docs/c.md")]
    [InlineData(1, false, "docs/a.md", "src/App.cs")]
    [InlineData(0, false)]
    public void Only_a_change_within_every_limit_passes(int lines, bool passes, params string[] paths)
    {
        Assert.Equal(passes, SmallChange.Passes(When(), Facts(new ChangeSize(paths, lines))));
    }

    [Fact]
    public void An_unknown_size_or_a_condition_without_limits_passes_nothing()
    {
        Assert.False(SmallChange.Passes(When(), Facts(null)));
        Assert.False(SmallChange.Passes(new JsonObject { ["target"] = "default-branch" }, Facts(new ChangeSize(["docs/a.md"], 1))));
        Assert.False(SmallChange.Passes(null, Facts(new ChangeSize(["docs/a.md"], 1))));
    }

    [Theory]
    [InlineData("other", null)]
    [InlineData(null, "main")]
    [InlineData("other", "main")]
    public void A_target_not_known_to_be_the_default_branch_passes_nothing(string? target, string? main)
    {
        Assert.False(SmallChange.Passes(When(), Facts(new ChangeSize(["docs/a.md"], 1), target, main)));
    }

    [Theory]
    [InlineData("AGENTS.md")]
    [InlineData("src/app/.claude/settings.json")]
    [InlineData("p/x.agent.md")]
    [InlineData("p/hooks/hooks.json")]
    [InlineData(".mcp.json")]
    [InlineData("docs/claude.md")]
    [InlineData("plugins/x/SKILL.md")]
    [InlineData("docs/CODEOWNERS")]
    [InlineData(".GitHub/workflows/ci.yml")]
    [InlineData(".devbook/config.json")]
    [InlineData(".claude/settings.json")]
    [InlineData("infra/main.tf")]
    [InlineData("LICENSE")]
    public void A_path_on_the_never_list_is_never_small(string path)
    {
        Assert.False(SmallChange.Passes(When(paths: path), Facts(new ChangeSize([path], 1))));
    }

    [Theory]
    [InlineData(11, 10, "docs/**")]
    [InlineData(1, 101, "docs/**")]
    [InlineData(0, 10, "docs/**")]
    [InlineData(1, 10, "**/*")]
    public void Limits_outside_the_contract_pass_nothing(int files, int lines, string path)
    {
        var when = When(files, lines, path);

        Assert.False(SmallChange.IsWellFormed(when["unlessSmall"]));
        Assert.False(SmallChange.Passes(when, Facts(new ChangeSize(["docs/a.md"], 1))));
    }
}
