namespace Backlog.UI.Components.UnitTests;

/// <summary>The devbook block view inside and outside a scope that takes remarks. What it
/// renders with no scope around it is pinned whole by <c>DevbookBlockMarkupTests</c>.</summary>
public sealed class DevbookMarkdownViewRemarkTests
{
    private static readonly IReadOnlyList<DevbookBlock> Blocks =
    [
        new DevbookHeadingBlock(3, "What the `schema` is", DevbookMeta.Empty) { BlockIndex = 3 },
        new DevbookParagraphBlock(MarkdownPreview.ParseInlines("One **database**.")) { BlockIndex = 5 },
        new DevbookListBlock(false, [MarkdownPreview.ParseInlines("First."), MarkdownPreview.ParseInlines("Second.")]) { BlockIndex = 6 },
        new DevbookTableBlock(new MdTable(
            new MdTableRow([new(MarkdownPreview.ParseInlines("Name")), new(MarkdownPreview.ParseInlines("Meaning"))]),
            [new MdTableRow([new(MarkdownPreview.ParseInlines("one")), new(MarkdownPreview.ParseInlines("the first"))])],
            [])) { BlockIndex = 7 },
        new DevbookCodeBlock("annotation", "author: someone\ndate: 2026-12-24\nbody: Is this so?") { BlockIndex = 8 },
        new DevbookCodeBlock("csharp", "var x = 1;") { BlockIndex = 9 },
        new DevbookDividerBlock { BlockIndex = 10 },
        new DevbookParagraphBlock(MarkdownPreview.ParseInlines("Placed nowhere.")),
    ];

    private static IRenderedComponent<MarkdownRemarkScope> Render(BunitContext context, bool takesRemarks)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context.Render<MarkdownRemarkScope>(p =>
        {
            p.AddChildContent<DevbookMarkdownView>(view => view.Add(v => v.Blocks, Blocks));
            if (takesRemarks) p.Add(scope => scope.OnAddComment, _ => { });
        });
    }

    [Fact]
    public void Each_placed_block_takes_a_remark_and_a_review_note_does_not()
    {
        using var context = new BunitContext();

        var view = Render(context, takesRemarks: true);

        Assert.Equal(["3", "5", "6", "7", "9", "10"], view.FindAll(".md-block-row").Select(row => row.GetAttribute("data-block")));
        Assert.Equal(
            [
                "Comment on \"What the schema is\"",
                "Comment on \"One database.\"",
                "Comment on \"First.\"",
                "Comment on \"Name | Meaning\"",
                "Comment on \"var x = 1;\"",
                "Comment on this passage",
            ],
            view.FindAll(".md-block__comment").Select(button => button.GetAttribute("aria-label")));
        Assert.Contains("Is this so?", view.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void In_a_scope_that_takes_no_remarks_the_blocks_are_drawn_as_without_one()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var alone = context.Render<DevbookMarkdownView>(p => p.Add(v => v.Blocks, Blocks));

        var scope = Render(context, takesRemarks: false);

        Assert.Equal(alone.Markup, scope.FindComponent<DevbookMarkdownView>().Markup);
    }
}
