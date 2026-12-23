using Backlog.SharedKernel.Devbook;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// A page that draws a thread on a chapter and on a sub-chapter it holds shows each
/// remark once: in the sub-chapter's thread, never again in the chapter's. The marks
/// count the sub-chapters still.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-card-carries-the-remarks-of-its-chapter</remarks>
public sealed class DomainPageRemarkThreadsTests
{
    private const string GlossaryPath = ".devbook/domain/tasks/domain.md";
    private const string GlossaryStorePath = ".domain/tasks/domain.md";

    private const string Glossary = """
        # Tasks

        ```meta
        type: domain
        ```

        ## Ubiquitous language

        ```meta
        type: ubiquitous-language
        ```

        The words of the tasks context.

        ### Remark

        ```meta
        type: term
        ```

        A note a person leaves on a chapter.
        """;

    private const string MixedGlossary = """
        # Tasks

        ```meta
        type: domain
        ```

        ## Ubiquitous language

        ```meta
        type: ubiquitous-language
        ```

        The words of the tasks context.

        ### Backlog

        The work not yet started.

        ### Ordering

        ```meta
        type: rule
        ```

        A task above another is done first.
        """;

    private const string ActorsPath = ".devbook/domain/tasks/actors.md";
    private const string ActorsStorePath = ".domain/tasks/actors.md";

    private const string Actors = """
        # Actors

        ## People

        ```meta
        type: actor-group
        ```

        Who works with tasks.

        ### Owner

        ```meta
        type: actor
        ```

        The person a task belongs to.
        """;

    [Fact]
    public void A_term_remark_on_the_glossary_page_is_in_the_terms_thread_alone()
    {
        var blocks = MarkdownPreview.ParseDocument(Glossary);
        var term = HeadingIndex(blocks, "Remark");
        var grouping = ParagraphIndex(blocks, "The words of the tasks context.");
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var page = context.Render<CascadingValue<DomainChapterRemarks>>(p => p
            .Add(c => c.Value, Remarks(GlossaryStorePath, blocks, Glossary, new MarkdownComment("on-term", term, "Is a remark a note?"), new MarkdownComment("on-grouping", grouping, "Which context?")))
            .AddChildContent<DomainUnitPage>(v => v.Add(c => c.File, DomainUnits.Parse(Glossary, GlossaryPath))));

        var termRow = page.Find("[data-testid='domain-glossary-term'][data-term='Remark']");
        Assert.Single(page.FindAll("[data-testid='markdown-comment-body-on-term']"));
        Assert.Single(termRow.QuerySelectorAll("[data-testid='markdown-comment-body-on-term']"));
        Assert.Single(page.FindAll("[data-testid='markdown-comment-body-on-grouping']"));
        Assert.Empty(termRow.QuerySelectorAll("[data-testid='markdown-comment-body-on-grouping']"));
    }

    [Fact]
    public void An_untyped_term_remark_on_the_glossary_page_is_in_the_terms_thread_alone()
    {
        var blocks = MarkdownPreview.ParseDocument(MixedGlossary);
        using var context = new BunitContext();
        var page = RenderGlossary(context, blocks, new MarkdownComment("on-untyped", HeadingIndex(blocks, "Backlog"), "Or the queue?"));

        var termRow = page.Find("[data-testid='domain-glossary-term'][data-term='Backlog']");
        Assert.Single(page.FindAll("[data-testid='markdown-comment-body-on-untyped']"));
        Assert.Single(termRow.QuerySelectorAll("[data-testid='markdown-comment-body-on-untyped']"));
    }

    [Fact]
    public void A_remark_on_a_glossary_child_no_row_draws_is_in_the_groupings_thread()
    {
        var blocks = MarkdownPreview.ParseDocument(MixedGlossary);
        using var context = new BunitContext();
        var page = RenderGlossary(context, blocks, new MarkdownComment("on-rule", HeadingIndex(blocks, "Ordering"), "Always?"));

        var remark = Assert.Single(page.FindAll("[data-testid='markdown-comment-body-on-rule']"));
        Assert.Null(remark.Closest("[data-testid='domain-glossary-term']"));
    }

    [Fact]
    public void A_remark_on_a_typed_sub_chapter_of_a_file_page_is_in_its_own_section_alone()
    {
        var blocks = MarkdownPreview.ParseDocument(Actors);
        var owner = HeadingIndex(blocks, "Owner");
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        var page = context.Render<CascadingValue<DomainChapterRemarks>>(p => p
            .Add(c => c.Value, Remarks(ActorsStorePath, blocks, Actors, new MarkdownComment("on-owner", owner, "Or the assignee?")))
            .AddChildContent<DomainFilePage>(v => v.Add(c => c.File, DomainUnits.Parse(Actors, ActorsPath))));

        var remark = Assert.Single(page.FindAll("[data-testid='markdown-comment-body-on-owner']"));
        Assert.Equal("owner", remark.Closest("[data-testid='domain-file-chapter']")?.GetAttribute("data-chapter"));
    }

    [Fact]
    public void A_chapters_mark_still_counts_its_sub_chapters_remarks()
    {
        var blocks = MarkdownPreview.ParseDocument(Actors);
        var remarks = Remarks(ActorsStorePath, blocks, Actors, new MarkdownComment("on-owner", HeadingIndex(blocks, "Owner"), "Or the assignee?"));

        Assert.Equal(1, remarks.On($"{ActorsPath}#people")?.Open);
        Assert.Empty(remarks.On($"{ActorsPath}#people", [$"{ActorsPath}#owner"])!.Comments);
        Assert.Single(remarks.On($"{ActorsPath}#owner", [$"{ActorsPath}#owner"])!.Comments);
    }

    private static IRenderedComponent<CascadingValue<DomainChapterRemarks>> RenderGlossary(BunitContext context, IReadOnlyList<MdBlock> blocks, MarkdownComment comment)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        return context.Render<CascadingValue<DomainChapterRemarks>>(p => p
            .Add(c => c.Value, Remarks(GlossaryStorePath, blocks, MixedGlossary, comment))
            .AddChildContent<DomainUnitPage>(v => v.Add(c => c.File, DomainUnits.Parse(MixedGlossary, GlossaryPath))));
    }

    private static DomainChapterRemarks Remarks(string path, IReadOnlyList<MdBlock> blocks, string text, params MarkdownComment[] comments) =>
        new() { Files = [new DomainRemarkedFile(path, blocks, comments, text)] };

    private static int HeadingIndex(IReadOnlyList<MdBlock> blocks, string text) =>
        IndexOf(blocks, block => block is MdHeading heading && MarkdownRender.PlainText(heading.Content) == text);

    private static int ParagraphIndex(IReadOnlyList<MdBlock> blocks, string text) =>
        IndexOf(blocks, block => block is MdParagraph paragraph && MarkdownRender.PlainText(paragraph.Content) == text);

    private static int IndexOf(IReadOnlyList<MdBlock> blocks, Func<MdBlock, bool> match)
    {
        for (var index = 0; index < blocks.Count; index++)
        {
            if (match(blocks[index])) return index;
        }

        throw new InvalidOperationException("The fixture has no such block.");
    }
}
