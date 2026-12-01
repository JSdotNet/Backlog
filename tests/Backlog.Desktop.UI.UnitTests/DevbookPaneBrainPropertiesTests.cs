using Bunit;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A Brain note's top <c>meta</c> block drawn as a Properties panel beside the note
/// (.devbook/domain/brain/features.md#brain-mode-of-the-devbook-pane): one row per
/// field, key then value, in the block's order, the block itself kept out of the
/// rendered body and still in the editor.
/// </summary>
public sealed class DevbookPaneBrainPropertiesTests
{
    private const string Meeting = """
        # Grootboek

        ```meta
        type: meeting-note
        date: 2026-10-01
        customer: Amsterdam
        attendees: [Ann, Bob]
        ```

        Demo of the ledger flow.
        """;

    [Fact]
    public async Task The_top_meta_block_is_a_properties_panel_in_the_blocks_order()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/grootboek.md", Meeting);

        var component = harness.RenderBrain();
        var panel = component.WaitForElement("[data-testid='brain-note-properties']");

        Assert.Equal("Properties", panel.QuerySelector("h4")!.TextContent.Trim());
        var rows = panel.QuerySelectorAll(".brain-note__property");
        Assert.Equal(["type", "date", "customer", "attendees"], rows.Select(row => row.QuerySelector("dt")!.TextContent.Trim()));
        Assert.Equal(["meeting-note", "2026-10-01", "Amsterdam", "Ann, Bob"], rows.Select(row => row.QuerySelector("dd")!.TextContent.Trim()));
    }

    [Fact]
    public async Task The_block_is_left_out_of_the_rendered_body()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/grootboek.md", Meeting);

        var component = harness.RenderBrain();
        component.WaitForElement("[data-testid='brain-note-properties']");

        var body = component.Find(".brain-note__body");
        Assert.Contains("Demo of the ledger flow.", body.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("meeting-note", body.TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("customer", body.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_note_without_a_meta_block_draws_no_panel()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/plain.md", "# Plain\n\nJust prose.\n");

        var component = harness.RenderBrain();
        component.WaitForAssertion(() => Assert.Contains("Just prose.", component.Markup, StringComparison.Ordinal));

        Assert.Empty(component.FindAll("[data-testid='brain-note-properties']"));
    }

    [Fact]
    public async Task The_editor_still_edits_the_raw_block()
    {
        await using var harness = DevbookPaneBrainHarness.Create();
        harness.WriteNote(BrainConventions.FileName, "## Areas\n\n- Work — `work`\n");
        harness.WriteNote("work/grootboek.md", Meeting);

        var component = harness.RenderBrain();
        component.WaitForElement("[data-testid='brain-note-properties']");

        await component.InvokeAsync(() => component.Find("[data-testid='brain-note-file-edit']").Click());
        var editor = component.WaitForElement("[data-testid='devbook-chapter-surface'] textarea");

        Assert.Contains("```meta\ntype: meeting-note", editor.GetAttribute("value"), StringComparison.Ordinal);
        Assert.Empty(component.FindAll("[data-testid='brain-note-properties']"));
    }
}
