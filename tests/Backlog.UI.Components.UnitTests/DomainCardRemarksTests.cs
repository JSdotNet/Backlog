namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The remark control a Domain view card carries, alone: its mark, its thread, where
/// its add control starts a remark, and nothing to write with while the host binds no
/// callbacks.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-card-carries-the-remarks-of-its-chapter</remarks>
public sealed class DomainCardRemarksTests
{
    private const string Path = ".domain/devbook/features.md";
    private const string Capture = ".devbook/domain/devbook/features.md#capture";

    private static readonly IReadOnlyList<MdBlock> FileBlocks = MarkdownPreview.ParseDocument(
        "# Features\n\nLead.\n\n## Capture\n\nFirst paragraph.\n\nSecond paragraph.\n\n## Triage\n\nTriage paragraph.\n");

    private static readonly MarkdownComment[] Comments =
    [
        new("on-heading", 2, "Still true?"),
        new("on-paragraph", 4, "Is this right?"),
        new("done", 3, "Fixed.", Resolved: true),
        new("elsewhere", 6, "Not Capture's.")
    ];

    [Fact]
    public void The_mark_shows_the_chapters_open_count()
    {
        using var context = new BunitContext();

        var view = Render(context, Remarks(), DomainCardRemarksShape.Mark);

        var mark = view.Find("[data-testid='domain-card-remark-mark']");
        Assert.Equal("open", mark.GetAttribute("data-state"));
        Assert.Equal("2", mark.QuerySelector(".devbook-remark-mark__pill")!.TextContent);
    }

    [Fact]
    public void The_thread_lists_the_chapters_remarks_and_no_other()
    {
        using var context = new BunitContext();

        var view = Render(context, Remarks(), DomainCardRemarksShape.Thread);

        Assert.Single(view.FindAll("[data-testid='markdown-comment-body-on-heading']"));
        Assert.Single(view.FindAll("[data-testid='markdown-comment-body-on-paragraph']"));
        Assert.Single(view.FindAll("[data-testid='markdown-comment-body-done']"));
        Assert.Empty(view.FindAll("[data-testid='markdown-comment-body-elsewhere']"));
    }

    [Fact]
    public void Add_starts_a_remark_on_the_chapters_heading_in_its_file()
    {
        using var context = new BunitContext();
        DomainRemarkStart? started = null;
        var remarks = Remarks(onAdd: EventCallback.Factory.Create<DomainRemarkStart>(this, start => started = start));

        var view = Render(context, remarks, DomainCardRemarksShape.Add);
        var add = view.Find("button.md-block__comment[data-testid='domain-card-remark-add']");
        Assert.Equal("Add a remark on Capture", add.GetAttribute("aria-label"));
        add.Click();

        Assert.Equal(new DomainRemarkStart(Path, new MarkdownCommentStart(2)), started);
    }

    [Fact]
    public void A_chapter_with_no_remarks_draws_no_thread_and_still_offers_the_icon()
    {
        using var context = new BunitContext();
        var remarks = Remarks(onAdd: EventCallback.Factory.Create<DomainRemarkStart>(this, _ => { }), comments: []);

        Assert.Empty(Render(context, remarks, DomainCardRemarksShape.Thread).Nodes);
        Assert.Single(Render(context, remarks, DomainCardRemarksShape.Add).FindAll("[data-testid='domain-card-remark-add']"));
    }

    [Fact]
    public async Task The_selection_button_starts_a_remark_on_the_block_that_holds_the_words()
    {
        using var context = new BunitContext();
        DomainRemarkStart? started = null;
        var view = RenderOnPage(context, Remarks(onAdd: EventCallback.Factory.Create<DomainRemarkStart>(this, start => started = start)));

        var selection = view.FindComponent<DomainRemarkSelection>();
        await view.InvokeAsync(() => selection.Instance.CommentOnSelectionAsync(Capture, "Second"));

        Assert.Equal(new DomainRemarkStart(Path, new MarkdownCommentStart(4, "Second")), started);
        var attached = Assert.Single(context.JSInterop.Invocations["backlogSelectionComment.attach"]);
        Assert.Equal(view.Find(".domain-remark-selection").GetAttribute("data-md-select"), attached.Arguments[0]);
    }

    [Fact]
    public void The_icon_keeps_the_words_selected_in_its_card()
    {
        using var context = new BunitContext();
        context.JSInterop.Setup<string?>("backlogSelectionComment.quote", call => Equals(call.Arguments[1], Capture)).SetResult("Second paragraph.");
        DomainRemarkStart? started = null;
        var view = RenderOnPage(context, Remarks(onAdd: EventCallback.Factory.Create<DomainRemarkStart>(this, start => started = start)));

        view.Find("[data-testid='domain-card-remark-add']").Click();

        Assert.Equal(new DomainRemarkStart(Path, new MarkdownCommentStart(4, "Second paragraph.")), started);
    }

    [Fact]
    public void Without_callbacks_no_selection_starts_a_remark()
    {
        using var context = new BunitContext();

        var view = RenderOnPage(context, Remarks());

        Assert.Null(view.Find(".domain-remark-selection").GetAttribute("data-md-select"));
        Assert.Empty(context.JSInterop.Invocations["backlogSelectionComment.attach"]);
        Assert.Empty(view.FindAll("[data-testid='domain-card-remark-add']"));
        Assert.Null(Remarks().RegionOf(Capture));
    }

    [Fact]
    public void A_remark_started_on_a_shown_passage_goes_against_its_block_in_the_file()
    {
        using var context = new BunitContext();
        DomainRemarkStart? started = null;
        var remarks = Remarks(onAdd: EventCallback.Factory.Create<DomainRemarkStart>(this, start => started = start));

        var view = Render(context, remarks, DomainCardRemarksShape.Thread);
        // The third passage shown is "Second paragraph.", block 4 of the file.
        view.Find("[data-testid='markdown-comment-2']").Click();

        Assert.NotNull(started);
        Assert.Equal(Path, started.Path);
        Assert.Equal(4, started.Start.BlockIndex);
    }

    [Fact]
    public void Without_callbacks_the_thread_offers_nothing_to_write_with()
    {
        using var context = new BunitContext();

        var view = Render(context, Remarks(), DomainCardRemarksShape.Thread);

        Assert.Single(view.FindAll("[data-testid='markdown-comment-body-on-heading']"));
        foreach (var control in new[] { "resolve", "edit", "reply-start", "delete" })
        {
            Assert.Empty(view.FindAll($"[data-testid^='markdown-comment-{control}-']"));
        }
    }

    private static DomainChapterRemarks Remarks(EventCallback<DomainRemarkStart> onAdd = default, IReadOnlyList<MarkdownComment>? comments = null) =>
        new()
        {
            Files = [new DomainRemarkedFile(Path, FileBlocks, comments ?? Comments)],
            OnAdd = onAdd
        };

    /// <summary>The add icon on a page that takes the reader's selection.</summary>
    private static IRenderedComponent<CascadingValue<DomainChapterRemarks>> RenderOnPage(BunitContext context, DomainChapterRemarks remarks)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        return context.Render<CascadingValue<DomainChapterRemarks>>(p => p
            .Add(c => c.Value, remarks)
            .AddChildContent<DomainRemarkSelection>(s => s
                .AddChildContent<DomainCardRemarks>(v => v
                    .Add(c => c.Reference, Capture)
                    .Add(c => c.Shape, DomainCardRemarksShape.Add))));
    }

    private static IRenderedComponent<CascadingValue<DomainChapterRemarks>> Render(
        BunitContext context,
        DomainChapterRemarks remarks,
        DomainCardRemarksShape shape)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        return context.Render<CascadingValue<DomainChapterRemarks>>(p => p
            .Add(c => c.Value, remarks)
            .AddChildContent<DomainCardRemarks>(v => v
                .Add(c => c.Reference, Capture)
                .Add(c => c.Shape, shape)));
    }
}
