namespace Backlog.Infrastructure.Mcp.UnitTests;

/// <summary>The former names a <see cref="McpToolCatalog"/> takes from its sets (local ADR 0073 §10).</summary>
public class McpToolCatalogTests
{
    [Fact]
    public void A_former_name_stands_for_its_tool_and_is_not_published()
    {
        var catalog = new McpToolCatalog([Set(("old_tool", "new_tool"))]);

        Assert.Equal("new_tool", catalog.FormerNames["old_tool"]);
        Assert.DoesNotContain("old_tool", catalog.ToolNames);
    }

    [Theory]
    [InlineData("other_tool", "new_tool")]
    [InlineData("old_tool", "missing_tool")]
    public void A_former_name_still_published_or_standing_for_no_tool_is_refused(string former, string current) =>
        Assert.Throws<ArgumentException>(() => new McpToolCatalog([Set((former, current))]));

    [Fact]
    public void A_former_name_claimed_by_two_sets_is_refused()
    {
        var second = new McpToolSet([], new Dictionary<string, string>(), new Dictionary<string, string>())
        {
            FormerNames = new Dictionary<string, string> { ["old_tool"] = "other_tool" },
        };

        Assert.Throws<ArgumentException>(() => new McpToolCatalog([Set(("old_tool", "new_tool")), second]));
    }

    private static McpToolSet Set((string Former, string Current) name) =>
        new(
            [new McpToolGroup(FeatureKey: null, typeof(McpToolCatalogTests), ["new_tool", "other_tool"])],
            new Dictionary<string, string>(),
            new Dictionary<string, string>())
        {
            FormerNames = new Dictionary<string, string> { [name.Former] = name.Current },
        };
}
