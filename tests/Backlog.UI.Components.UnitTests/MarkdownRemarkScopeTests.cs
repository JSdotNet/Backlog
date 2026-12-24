using Microsoft.JSInterop;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// A document a host draws in its own shape, taking remarks on the passages it marks: the
/// scope is the selection script's root, a passage one file block with its comment button.
/// The class names and attributes asserted here are the ones components.js finds them by.
/// </summary>
public sealed class MarkdownRemarkScopeTests
{
    private const string SelectionAttach = "backlogSelectionComment.attach";
    private const string SelectionDetach = "backlogSelectionComment.detach";
    private const string SelectionQuote = "backlogSelectionComment.quote";

    private static readonly RenderFragment Passages = builder =>
    {
        Passage(builder, 0, 4, "The headline.");
        Passage(builder, 10, 7, "A constraint.");
        Passage(builder, 20, null, "Nowhere in the file.");
    };

    private static void Passage(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder, int sequence, int? index, string text)
    {
        builder.OpenComponent<MarkdownRemarkPassage>(sequence);
        builder.AddComponentParameter(sequence + 1, nameof(MarkdownRemarkPassage.BlockIndex), index);
        builder.AddComponentParameter(sequence + 2, nameof(MarkdownRemarkPassage.Label), MarkdownRemarkPassage.LabelFor(text));
        builder.AddComponentParameter(sequence + 3, nameof(MarkdownRemarkPassage.ChildContent), (RenderFragment)(content => content.AddMarkupContent(0, $"<p>{text}</p>")));
        builder.CloseComponent();
    }

    private static BunitContext ScriptedContext()
    {
        var context = new BunitContext();
        context.JSInterop.SetupVoid(SelectionAttach, _ => true).SetVoidResult();
        context.JSInterop.SetupVoid(SelectionDetach, _ => true).SetVoidResult();
        context.JSInterop.Setup<string?>(SelectionQuote, _ => true).SetResult(null);
        return context;
    }

    private static IRenderedComponent<MarkdownRemarkScope> Render(BunitContext context, List<MarkdownCommentStart>? added) =>
        context.Render<MarkdownRemarkScope>(p =>
        {
            p.Add(scope => scope.CssClass, "record").Add(scope => scope.TestId, "record").Add(scope => scope.ChildContent, Passages);
            if (added is not null) p.Add(scope => scope.OnAddComment, added.Add);
        });

    [Fact]
    public void Each_passage_the_file_places_wears_the_markup_the_selection_script_reads()
    {
        using var context = ScriptedContext();

        var scope = Render(context, []);

        var root = scope.Find("[data-testid='record']");
        Assert.Equal("record", root.ClassName);
        var attached = Assert.Single(context.JSInterop.Invocations[SelectionAttach]);
        Assert.Equal(root.GetAttribute("data-md-select"), attached.Arguments[0]);
        Assert.IsType<DotNetObjectReference<MarkdownRemarkScope>>(attached.Arguments[1]);

        Assert.Equal(["4", "7"], scope.FindAll("[data-md-select] .md-block-row").Select(row => row.GetAttribute("data-block")));
        Assert.Equal(2, scope.FindAll(".md-block-row[data-block] > .md-block > .md-block__affordances > .md-block__comment").Count);
        Assert.Equal(
            ["Comment on \"The headline.\"", "Comment on \"A constraint.\""],
            scope.FindAll(".md-block__comment").Select(button => button.GetAttribute("aria-label")));
    }

    [Fact]
    public void A_passage_with_no_place_in_the_file_is_drawn_bare()
    {
        using var context = ScriptedContext();

        var scope = Render(context, []);

        var bare = Assert.Single(scope.FindAll("p"), paragraph => paragraph.TextContent == "Nowhere in the file.");
        Assert.Equal("record", bare.ParentElement!.ClassName);
    }

    [Fact]
    public void Without_a_listener_the_scope_is_a_plain_div_and_no_passage_takes_a_remark()
    {
        // Strict, with nothing set up: any call at all would fail the render.
        using var context = new BunitContext();

        var scope = Render(context, added: null);

        scope.MarkupMatches("<div class=\"record\" data-testid=\"record\"><p>The headline.</p><p>A constraint.</p><p>Nowhere in the file.</p></div>");
        Assert.Empty(context.JSInterop.Invocations);
    }

    [Fact]
    public void A_passages_button_asks_for_a_remark_on_its_block_with_the_words_selected_in_it()
    {
        using var context = ScriptedContext();
        context.JSInterop.Setup<string?>(SelectionQuote, invocation => invocation.Arguments[1] is 7).SetResult("constraint");
        var added = new List<MarkdownCommentStart>();
        var scope = Render(context, added);

        scope.Find("[data-block='7'] .md-block__comment").Click();
        scope.Find("[data-block='4'] .md-block__comment").Click();

        Assert.Equal([new MarkdownCommentStart(7, "constraint"), new MarkdownCommentStart(4)], added);
    }

    [Fact]
    public async Task A_selection_asks_for_a_remark_on_its_passage_with_its_words()
    {
        using var context = ScriptedContext();
        var added = new List<MarkdownCommentStart>();
        var scope = Render(context, added);

        await scope.InvokeAsync(() => scope.Instance.CommentOnSelectionAsync(7, "constraint"));

        Assert.Equal([new MarkdownCommentStart(7, "constraint")], added);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(5)]
    [InlineData(99)]
    public async Task A_selection_on_no_passage_of_the_scope_asks_for_nothing(int index)
    {
        using var context = ScriptedContext();
        var added = new List<MarkdownCommentStart>();
        var scope = Render(context, added);

        await scope.InvokeAsync(() => scope.Instance.CommentOnSelectionAsync(index, "words"));

        Assert.Empty(added);
    }

    // --- Every button's name is its own -----------------------------------------

    private const string Shared = "[Proposed](#proposed). No person has accepted this ";

    /// <summary>The names of the buttons, in the order the passages are drawn.</summary>
    private static List<string?> Names(IRenderedComponent<MarkdownRemarkScope> scope) =>
        [.. scope.FindAll(".md-block__comment").Select(button => button.GetAttribute("aria-label"))];

    private static RenderFragment Drawn(params (int Index, string Text)[] passages) => builder =>
    {
        foreach (var (at, passage) in passages.Index()) Passage(builder, at * 10, passage.Index, passage.Text);
    };

    [Fact]
    public void Passages_that_open_alike_or_read_the_same_have_buttons_told_apart_by_their_place()
    {
        using var context = ScriptedContext();
        var scope = Render(context, []);

        // Drawn out of file order: the number follows the file.
        scope.Render(p => p.Add(s => s.ChildContent, Drawn((9, Shared + "section."), (2, Shared + "rule."), (5, Shared + "rule."), (7, "On its own."))));

        Assert.Equal(
            [
                "Comment on \"[Proposed](#proposed). No person has…\", 3 of 3",
                "Comment on \"[Proposed](#proposed). No person has…\", 1 of 3",
                "Comment on \"[Proposed](#proposed). No person has…\", 2 of 3",
                "Comment on \"On its own.\"",
            ],
            Names(scope));
    }

    /// <summary>Once settled, a later render costs what it costs a scope whose names never
    /// needed telling apart, so numbering starts no pass of its own.</summary>
    [Fact]
    public void A_settled_name_holds_over_a_later_render()
    {
        using var context = ScriptedContext();
        var alike = Drawn((1, "Same."), (2, "Same."));
        var apart = Drawn((1, "One."), (2, "Two."));
        var scope = Render(context, []);
        var control = Render(context, []);
        scope.Render(p => p.Add(s => s.ChildContent, alike));
        control.Render(p => p.Add(s => s.ChildContent, apart));
        var settled = Names(scope);
        var (before, controlBefore) = (scope.RenderCount, control.RenderCount);

        scope.Render(p => p.Add(s => s.ChildContent, alike));
        control.Render(p => p.Add(s => s.ChildContent, apart));

        Assert.Equal(["Comment on \"Same.\", 1 of 2", "Comment on \"Same.\", 2 of 2"], settled);
        Assert.Equal(settled, Names(scope));
        Assert.Equal(control.RenderCount - controlBefore, scope.RenderCount - before);
    }

    [Fact]
    public void A_passage_left_alone_with_its_words_goes_back_to_the_short_name()
    {
        using var context = ScriptedContext();
        var scope = Render(context, []);
        scope.Render(p => p.Add(s => s.ChildContent, Drawn((1, "Same."), (2, "Same."))));

        scope.Render(p => p.Add(s => s.ChildContent, Drawn((1, "Same."))));

        Assert.Equal(["Comment on \"Same.\""], Names(scope));
    }

    [Fact]
    public async Task A_passage_that_is_gone_takes_no_remark()
    {
        using var context = ScriptedContext();
        var added = new List<MarkdownCommentStart>();
        var scope = Render(context, added);

        scope.Render(p => p.Add(s => s.ChildContent, builder => Passage(builder, 0, 9, "Another record.")));
        await scope.InvokeAsync(() => scope.Instance.CommentOnSelectionAsync(4));
        await scope.InvokeAsync(() => scope.Instance.CommentOnSelectionAsync(9));

        Assert.Equal([new MarkdownCommentStart(9)], added);
    }

    [Fact]
    public void Without_the_selection_script_the_button_still_starts_a_remark()
    {
        using var context = new BunitContext();
        context.JSInterop.SetupVoid(SelectionAttach, _ => true).SetException(new JSException("backlogSelectionComment is not defined"));
        var added = new List<MarkdownCommentStart>();
        var scope = Render(context, added);

        scope.Find("[data-block='4'] .md-block__comment").Click();

        Assert.Equal([new MarkdownCommentStart(4)], added);
        Assert.Single(context.JSInterop.Invocations[SelectionAttach]);
    }

    [Fact]
    public void A_scope_that_stops_taking_remarks_withdraws_its_buttons_and_the_script()
    {
        using var context = ScriptedContext();
        var scope = Render(context, []);
        var id = scope.Find("[data-testid='record']").GetAttribute("data-md-select");

        scope.Render(p => p.Add(s => s.OnAddComment, default(EventCallback<MarkdownCommentStart>)));

        Assert.Empty(scope.FindAll(".md-block__comment"));
        Assert.Null(scope.Find("[data-testid='record']").GetAttribute("data-md-select"));
        Assert.Equal(id, Assert.Single(context.JSInterop.Invocations[SelectionDetach]).Arguments[0]);
    }

    [Fact]
    public async Task A_disposed_scope_lets_the_selection_script_go()
    {
        using var context = ScriptedContext();
        var id = Render(context, []).Find("[data-testid='record']").GetAttribute("data-md-select");

        await context.DisposeComponentsAsync();

        Assert.Equal(id, Assert.Single(context.JSInterop.Invocations[SelectionDetach]).Arguments[0]);
    }

    [Theory]
    [InlineData("Short.", "Comment on \"Short.\"")]
    [InlineData("  Two\n  lines. ", "Comment on \"Two lines.\"")]
    [InlineData("One local SQLite database is the canonical store for tasks.", "Comment on \"One local SQLite database is the…\"")]
    [InlineData("Backlog.Modules.Devbook.FileSystem.Documents.DocumentDevbook", "Comment on \"Backlog.Modules.Devbook.FileSystem.Docum…\"")]
    [InlineData("", "Comment on this passage")]
    [InlineData(null, "Comment on this passage")]
    public void A_buttons_name_opens_with_the_passages_first_words(string? text, string expected) =>
        Assert.Equal(expected, MarkdownRemarkPassage.LabelFor(text));
}
