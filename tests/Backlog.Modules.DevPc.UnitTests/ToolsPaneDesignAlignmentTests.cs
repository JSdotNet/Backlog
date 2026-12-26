using Backlog.Modules.DevPc.UI;
using Bunit;
using static Backlog.Modules.DevPc.UnitTests.ToolsPaneTests;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The pane's agreed design: no close of its own, the fold label in the tab's own noun,
/// and the enable switch.
/// </summary>
public sealed class ToolsPaneDesignAlignmentTests
{
    /// <summary>No close of its own (interaction-guidelines.md#shell-header, "A surface
    /// draws no close of its own"): the Tools option, Escape, or the OS close of a
    /// window of its own is the way out.</summary>
    [Fact]
    public void The_pane_draws_no_close_of_its_own()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:a", "a")));
        var pane = context.Render<ToolsPane>();

        Assert.Empty(pane.FindAll("[data-testid='tools-close']"));
        Assert.Empty(pane.FindAll("[aria-label='Close tools pane']"));
        Assert.Empty(pane.FindAll("[data-testid='tools-header'] svg.x-icon"));
    }

    [Fact]
    public void A_fold_names_its_rows_in_the_tabs_noun()
    {
        using var context = Context(FakeDevToolService.With(
            Tool("plugin:a", "a"), Tool("plugin:b", "b"), Tool("plugin:c", "c"),
            Tool("mcp:d", "d")));
        var pane = context.Render<ToolsPane>();

        Assert.Equal("Plugins · 3 plugins", FoldLabel(pane, "Plugin:"));
        Assert.Equal("MCP servers · 1 MCP server", FoldLabel(pane, "McpServer:"));
    }

    [Fact]
    public void A_rows_enable_control_is_a_switch_named_for_what_it_says()
    {
        using var context = Context(FakeDevToolService.With(Tool("plugin:a", "a")));
        var pane = context.Render<ToolsPane>();

        var control = pane.Find("[data-tool-key='plugin:a'] [role='switch']");
        Assert.Equal("true", control.GetAttribute("aria-checked"));

        var label = pane.Find($"#{control.GetAttribute("aria-labelledby")}");
        Assert.Equal("Enabled on this machine", label.TextContent.Trim());
        Assert.Contains("sr-only", label.ClassName, StringComparison.Ordinal);
    }

    [Fact]
    public void The_switch_disables_an_enabled_row_and_enables_a_disabled_one()
    {
        var service = FakeDevToolService.With(
            Tool("plugin:on", "on"),
            Tool("plugin:off", "off") with { ConfiguredEnabled = false });
        using var context = Context(service);
        var pane = context.Render<ToolsPane>();
        pane.Find("[data-testid='tools-tab-plugins']").Click();

        var off = pane.Find("[data-tool-key='plugin:off'] [role='switch']");
        Assert.Equal("false", off.GetAttribute("aria-checked"));

        pane.Find("[data-tool-key='plugin:on'] [role='switch']").Click();
        pane.WaitForAssertion(() => Assert.Equal(["plugin:on"], service.Disabled));

        pane.Find("[data-tool-key='plugin:off'] [role='switch']").Click();
        pane.WaitForAssertion(() => Assert.Equal(["plugin:off"], service.Enabled));
    }

    [Fact]
    public void The_switch_is_disabled_while_another_act_is_running()
    {
        var service = FakeDevToolService.With(Tool("plugin:a", "a"), Tool("plugin:b", "b"));
        using var context = Context(service);
        var pane = context.Render<ToolsPane>();

        Assert.False(pane.Find("[data-tool-key='plugin:a'] [role='switch']").HasAttribute("disabled"));

        // The act is not over until the list is read again, and that read is held open.
        var reading = new TaskCompletionSource();
        service.Reading = reading;
        pane.Find("[data-tool-key='plugin:b'] [role='switch']").Click();

        pane.WaitForAssertion(() => Assert.True(pane.Find("[data-tool-key='plugin:a'] [role='switch']").HasAttribute("disabled")));

        reading.SetResult();
        pane.WaitForAssertion(() => Assert.False(pane.Find("[data-tool-key='plugin:a'] [role='switch']").HasAttribute("disabled")));
    }

    private static string FoldLabel(IRenderedComponent<ToolsPane> pane, string group) =>
        Squashed(pane.Find($"[data-tool-group='{group}'] [data-testid='tools-group-toggle'] .fold__label").TextContent);

    /// <summary>Text with its markup whitespace collapsed, so an assertion reads the
    /// sentence a person sees.</summary>
    private static string Squashed(string text) =>
        string.Join(' ', text.Split((char[])[' ', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));
}
