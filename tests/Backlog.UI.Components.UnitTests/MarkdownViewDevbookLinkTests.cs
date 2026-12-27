namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// A devbook chapter writes its references in prose the same way it writes them
/// in a <c>meta</c> fence — a code span holding a repository path — so the two go
/// through the same plumbing and a reader can follow either.
///
/// <para>What is worth pinning is where that stops. A code span is a path far
/// less often than it is a command, a type name or a single word, and the read
/// view has no business turning any of those into a destination. So the rule is
/// deliberately narrow, and most of these tests are about what stays
/// <c>&lt;code&gt;</c>.</para>
/// </summary>
public sealed class MarkdownViewDevbookLinkTests
{
    [Fact]
    public void A_chapter_named_in_prose_is_a_reference_a_reader_can_follow()
    {
        using var context = new BunitContext();
        var followed = new List<DevbookReference>();

        var view = Render(
            context,
            "See `.domain/sessions/domain.md#invariants` for the rest.",
            parameters => parameters
                .Add(v => v.RenderDevbookMetadata, true)
                .Add(v => v.OnDevbookNavigate, EventCallback.Factory.Create<DevbookReference>(this, followed.Add)));

        view.Find("button.devbook-ref--action").Click();

        var reference = Assert.Single(followed);
        Assert.Equal(".domain/sessions/domain.md", reference.Path);
        Assert.Equal("invariants", reference.Slug);
    }

    [Fact]
    public void The_hosts_own_route_reaches_a_reference_in_prose_too()
    {
        using var context = new BunitContext();

        var view = Render(
            context,
            "See `.arc42/03-context-and-scope.md` for the system around this.",
            parameters => parameters
                .Add(v => v.RenderDevbookMetadata, true)
                .Add(v => v.DevbookHrefFor, reference => $"/knowledge/{reference.Path}"));

        var link = view.Find("a.devbook-ref--link");

        Assert.Equal("/knowledge/.arc42/03-context-and-scope.md", link.GetAttribute("href"));
        Assert.Equal("Context and scope", link.TextContent);
    }

    [Fact]
    public void A_path_written_as_the_reference_reads_as_its_name_with_the_path_as_the_tooltip()
    {
        // The span is nothing but the path, so there are no author's words to
        // keep: the sentence reads the chapter's name, and the path a reader can
        // still check is one hover away.
        using var context = new BunitContext();

        var view = Render(
            context,
            "Either mode the glossary defines (`.devbook/architecture/12-glossary.md#terms`).",
            parameters => parameters
                .Add(v => v.RenderDevbookMetadata, true)
                .Add(v => v.OnDevbookNavigate, EventCallback.Factory.Create<DevbookReference>(this, _ => { })));

        var button = view.Find("button.devbook-ref--action");

        Assert.Equal("Glossary › Terms", button.TextContent);
        Assert.Equal(".devbook/architecture/12-glossary.md#terms", button.GetAttribute("title"));
    }

    [Fact]
    public void A_link_whose_words_are_its_own_path_reads_as_the_name_too()
    {
        using var context = new BunitContext();

        var view = Render(
            context,
            "See [.domain/tasks/domain.md#task](.domain/tasks/domain.md#task).",
            parameters => parameters
                .Add(v => v.RenderDevbookMetadata, true)
                .Add(v => v.OnDevbookNavigate, EventCallback.Factory.Create<DevbookReference>(this, _ => { })));

        Assert.Equal("Tasks › Task", view.Find("button.devbook-ref--action").TextContent);
    }

    [Theory]
    [InlineData("order")]
    [InlineData("dotnet build Backlog.slnx")]
    [InlineData("MarkdownRender.Inlines")]
    [InlineData("src/Core/Backlog.UI.Components/wwwroot/components.css")]
    [InlineData(".domain/sessions")]
    [InlineData(".domain/naming.md and .domain/model.md")]
    public void Everything_that_is_not_plainly_a_chapter_stays_code(string span)
    {
        // A destination on a word, a command or a folder is a promise nothing can
        // keep. The rule asks for a known devbook folder at the front, `.md` at
        // the end, and nothing but a path in between.
        using var context = new BunitContext();

        var view = Render(context, $"Written as `{span}` in the prose.", parameters => parameters
            .Add(v => v.RenderDevbookMetadata, true));

        Assert.Equal(span, view.Find("code.md-inline-code").TextContent);
        Assert.Empty(view.FindAll(".devbook-ref"));
    }

    [Fact]
    public void Outside_a_knowledge_document_a_path_is_a_path_being_quoted()
    {
        // Most markdown in this product is an entry's body, where `.domain/x.md`
        // is a string somebody typed and there is nowhere to navigate to.
        using var context = new BunitContext();

        var view = Render(context, "See `.domain/sessions/domain.md` for the rest.");

        Assert.Equal(".domain/sessions/domain.md", view.Find("code.md-inline-code").TextContent);
        Assert.Empty(view.FindAll(".devbook-ref"));
    }

    [Fact]
    public void A_markdown_link_into_the_knowledge_folders_navigates_inside_the_app()
    {
        // It used to be an anchor with `target="_blank"` on a repository-relative
        // href, which resolves against the app's own origin and lands nowhere.
        using var context = new BunitContext();
        var followed = new List<DevbookReference>();

        var view = Render(
            context,
            "See [the sessions model](.domain/sessions/domain.md).",
            parameters => parameters
                .Add(v => v.RenderDevbookMetadata, true)
                .Add(v => v.OnDevbookNavigate, EventCallback.Factory.Create<DevbookReference>(this, followed.Add)));

        var button = view.Find("button.devbook-ref--action");

        // The author's words, not the path they point at — and the path on the
        // title, where it was already going for a reference.
        Assert.Equal("the sessions model", button.TextContent);
        Assert.Equal(".domain/sessions/domain.md", button.GetAttribute("title"));
        Assert.Empty(view.FindAll("a.md-link"));

        button.Click();

        Assert.Equal(".domain/sessions/domain.md", Assert.Single(followed).Path);
    }

    [Theory]
    [InlineData("https://learn.microsoft.com")]
    [InlineData("http://example.test/page")]
    [InlineData("mailto:someone@example.test")]
    public void A_link_that_leaves_the_app_is_left_exactly_as_it_was(string url)
    {
        using var context = new BunitContext();

        var view = Render(context, $"See [the docs]({url}).", parameters => parameters
            .Add(v => v.RenderDevbookMetadata, true));

        var link = view.Find("a.md-link");

        Assert.Equal(url, link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Empty(view.FindAll(".devbook-ref"));
    }

    [Fact]
    public void A_reference_nobody_can_follow_is_still_not_dressed_as_a_link()
    {
        // No href and no handler: the same bargain DevbookReferenceLink already
        // strikes for a metadata field, which is a code span again — so the prose
        // reads exactly as it did. The path stays the text here: with nothing to
        // hover onto, a name would hide the one thing a reader could look up.
        using var context = new BunitContext();

        var view = Render(context, "See `.tech/shared.md` for the rest.", parameters => parameters
            .Add(v => v.RenderDevbookMetadata, true));

        Assert.Equal(".tech/shared.md", view.Find("code.devbook-ref--inert").TextContent);
        Assert.Empty(view.FindAll("button.devbook-ref--action"));
    }

    [Fact]
    public void A_relative_link_navigates_to_the_chapter_it_resolves_to()
    {
        // How the devbook folders actually write a cross-context link. It used
        // to reach MarkdownRender as a schemeless URL, which is a relative href
        // with `target="_blank"` on it — the reader's browser, opening a path that
        // means nothing outside a checkout.
        using var context = new BunitContext();
        var followed = new List<DevbookReference>();

        var view = Render(
            context,
            "Gathered under a [backlog entry](../tasks/domain.md#task).",
            parameters => parameters
                .Add(v => v.RenderDevbookMetadata, true)
                .Add(v => v.DevbookDocumentPath, ".domain/roadmap/features.md")
                .Add(v => v.OnDevbookNavigate, EventCallback.Factory.Create<DevbookReference>(this, followed.Add)));

        var button = view.Find("button.devbook-ref--action");

        Assert.Equal("backlog entry", button.TextContent);
        Assert.Empty(view.FindAll("a.md-link"));

        button.Click();

        var reference = Assert.Single(followed);
        Assert.Equal(".domain/tasks/domain.md", reference.Path);
        Assert.Equal("task", reference.Slug);
    }

    [Fact]
    public void An_anchor_on_its_own_resolves_to_the_chapter_that_is_open()
    {
        using var context = new BunitContext();
        var followed = new List<DevbookReference>();

        var view = Render(
            context,
            "See [the deviation](#surface-and-border-deviation) below.",
            parameters => parameters
                .Add(v => v.RenderDevbookMetadata, true)
                .Add(v => v.DevbookDocumentPath, ".design/component-libraries.md")
                .Add(v => v.OnDevbookNavigate, EventCallback.Factory.Create<DevbookReference>(this, followed.Add)));

        view.Find("button.devbook-ref--action").Click();

        var reference = Assert.Single(followed);
        Assert.Equal(".design/component-libraries.md", reference.Path);
        Assert.Equal("surface-and-border-deviation", reference.Slug);
    }

    [Theory]
    // An image beside the chapter, linked rather than embedded.
    [InlineData("assets/task-inline-markdown-editing.png")]
    // A path that climbs out of the repository.
    [InlineData("../../../etc/passwd")]
    // A real file, outside every section.
    [InlineData("../../README.md")]
    public void A_relative_link_that_reaches_no_chapter_is_text_rather_than_a_browser_anchor(string target)
    {
        // The words stay, because the author wrote them; the destination does
        // not, because there is none. Same bargain MarkdownRender already strikes
        // for a scheme it will not put in an href.
        using var context = new BunitContext();

        var view = Render(
            context,
            $"See [the thing]({target}).",
            parameters => parameters
                .Add(v => v.RenderDevbookMetadata, true)
                .Add(v => v.DevbookDocumentPath, ".domain/roadmap/features.md"));

        Assert.Equal("the thing", view.Find("span.md-link--inert").TextContent);
        Assert.Empty(view.FindAll("a.md-link"));
        Assert.Empty(view.FindAll(".devbook-ref"));
    }

    [Fact]
    public void A_link_into_a_dot_folder_that_is_not_a_section_is_inert_like_its_code_span_is()
    {
        // The two spellings of one target had drifted apart: written as a code span
        // it parsed from the repository root, found no section and stayed
        // <code>; written as a link it was walked against the chapter's own folder
        // and came back as `.design/.github/…`, which opens with a section and so
        // rendered as a control that goes nowhere.
        using var context = new BunitContext();

        var view = Render(
            context,
            "Named in [the naming rules](.github/instructions/naming.instructions.md) as well.",
            parameters => parameters
                .Add(v => v.RenderDevbookMetadata, true)
                .Add(v => v.DevbookDocumentPath, ".design/component-libraries.md")
                .Add(v => v.OnDevbookNavigate, EventCallback.Factory.Create<DevbookReference>(this, _ => { })));

        Assert.Equal("the naming rules", view.Find("span.md-link--inert").TextContent);
        Assert.Empty(view.FindAll(".devbook-ref"));
        Assert.Empty(view.FindAll("a.md-link"));
    }

    [Fact]
    public void A_relative_link_in_an_entry_body_is_left_exactly_as_it_was()
    {
        // Most markdown in this product is not a knowledge document, and none of
        // this reaches it: an entry body's link renders as the anchor it has
        // always rendered as, whatever it points at.
        using var context = new BunitContext();

        var view = Render(context, "See [the thing](../tasks/domain.md#task).");

        var link = view.Find("a.md-link");

        Assert.Equal("../tasks/domain.md#task", link.GetAttribute("href"));
        Assert.Equal("_blank", link.GetAttribute("target"));
        Assert.Empty(view.FindAll(".devbook-ref"));
        Assert.Empty(view.FindAll("span.md-link--inert"));
    }

    [Fact]
    public void A_relative_code_span_is_still_a_code_span()
    {
        // Only links are resolved against the document. A code span in prose is a
        // file name being quoted far more often than it is a destination, and
        // `domain.md` is the most quotable name in the repository.
        using var context = new BunitContext();

        var view = Render(context, "Written in `domain.md` as well.", parameters => parameters
            .Add(v => v.RenderDevbookMetadata, true)
            .Add(v => v.DevbookDocumentPath, ".domain/roadmap/features.md"));

        Assert.Equal("domain.md", view.Find("code.md-inline-code").TextContent);
        Assert.Empty(view.FindAll(".devbook-ref"));
    }

    [Fact]
    public void The_document_path_alone_says_this_is_a_knowledge_document()
    {
        // The instruction files are read in the pane and carry no `meta` fence, so
        // the fence-reading switch says nothing about them. Saying which document
        // is being rendered is itself the statement that it is one.
        using var context = new BunitContext();
        var followed = new List<DevbookReference>();

        var view = Render(
            context,
            "See [the rule](.design/accessibility.md#names-roles).",
            parameters => parameters
                .Add(v => v.DevbookDocumentPath, ".github/instructions/ui-components.instructions.md")
                .Add(v => v.OnDevbookNavigate, EventCallback.Factory.Create<DevbookReference>(this, followed.Add)));

        view.Find("button.devbook-ref--action").Click();

        Assert.Equal(".design/accessibility.md", Assert.Single(followed).Path);
    }

    [Fact]
    public void Code_in_a_web_links_words_draws_as_code_inside_the_link()
    {
        using var context = new BunitContext();

        var view = Render(context, "Never use [`EnablePreviewFeatures` here](https://learn.microsoft.com).");

        var link = view.Find("a.md-link");
        Assert.Equal("EnablePreviewFeatures here", link.TextContent);
        Assert.Equal("EnablePreviewFeatures", link.QuerySelector("code.md-inline-code")?.TextContent);
    }

    [Fact]
    public void Code_in_a_chapter_links_words_draws_as_code_inside_the_reference()
    {
        using var context = new BunitContext();

        var view = Render(
            context,
            "See [`color-scheme.md`](.design/color-scheme.md).",
            parameters => parameters
                .Add(v => v.RenderDevbookMetadata, true)
                .Add(v => v.OnDevbookNavigate, EventCallback.Factory.Create<DevbookReference>(this, _ => { })));

        var button = view.Find("button.devbook-ref--action");
        Assert.Equal("color-scheme.md", button.TextContent);
        Assert.NotNull(button.QuerySelector("code.md-inline-code"));
    }

    [Theory]
    [InlineData("javascript:x", false)]
    [InlineData("src/Program.cs", true)]
    public void Code_in_the_words_of_a_link_nobody_can_follow_still_draws_as_code(string url, bool devbook)
    {
        using var context = new BunitContext();

        var view = Render(
            context,
            $"See [`Program.cs`]({url}).",
            parameters => parameters.Add(v => v.RenderDevbookMetadata, devbook));

        Assert.Equal("Program.cs", view.Find(".md-link--inert code.md-inline-code").TextContent);
    }

    [Fact]
    public void A_backtick_with_no_partner_in_a_links_words_stays_as_typed()
    {
        using var context = new BunitContext();

        var view = Render(context, "See [a ` mark](https://example.com).");

        Assert.Equal("a ` mark", view.Find("a.md-link").TextContent);
        Assert.Empty(view.FindAll("code"));
    }

    private static IRenderedComponent<MarkdownView> Render(
        BunitContext context,
        string source,
        Action<ComponentParameterCollectionBuilder<MarkdownView>>? extra = null) =>
        context.Render<MarkdownView>(parameters =>
        {
            parameters.Add(v => v.Blocks, MarkdownPreview.Parse(source));
            extra?.Invoke(parameters);
        });
}
