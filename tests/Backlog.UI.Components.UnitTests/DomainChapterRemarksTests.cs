namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// Which remarks a Domain view card carries: those whose block, anchored as the read
/// view anchors it, lies between the chapter's heading and the next heading of the same
/// or a higher level.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-card-carries-the-remarks-of-its-chapter</remarks>
public sealed class DomainChapterRemarksTests
{
    private const string Path = ".domain/devbook/features.md";
    private const string Capture = ".devbook/domain/devbook/features.md#capture";
    private const string QuickCapture = ".devbook/domain/devbook/features.md#quick-capture";
    private const string Triage = ".devbook/domain/devbook/features.md#triage";

    private const string Features = """
        # Features

        Lead.

        ## Capture

        First paragraph.

        Second paragraph.

        ### Quick capture

        Sub paragraph.

        ## Triage

        Triage paragraph.
        """;

    private static readonly IReadOnlyList<MdBlock> FileBlocks = MarkdownPreview.ParseDocument(Features);

    [Fact]
    public void A_remark_on_the_heading_is_on_its_card()
    {
        var remarks = For(FileBlocks, Remark("a", IndexOf(FileBlocks, "Capture")));

        Assert.Equal(["a"], Ids(remarks, Capture));
    }

    [Fact]
    public void A_remark_on_a_paragraph_inside_the_chapter_is_on_its_card()
    {
        var remarks = For(FileBlocks, Remark("a", IndexOf(FileBlocks, "Second paragraph.")));

        Assert.Equal(["a"], Ids(remarks, Capture));
    }

    [Fact]
    public void A_remark_on_the_next_chapter_of_the_same_level_is_not_on_the_card()
    {
        var remarks = For(FileBlocks, Remark("a", IndexOf(FileBlocks, "Triage paragraph.")));

        Assert.Empty(Ids(remarks, Capture));
    }

    [Fact]
    public void A_sub_chapters_remark_is_on_its_parents_card_too()
    {
        var remarks = For(FileBlocks, Remark("a", IndexOf(FileBlocks, "Sub paragraph.")));

        Assert.Equal(["a"], Ids(remarks, Capture));
        Assert.Equal(["a"], Ids(remarks, QuickCapture));
    }

    [Fact]
    public void A_remark_whose_block_moved_follows_it_by_digest_to_its_card()
    {
        var stored = IndexOf(FileBlocks, "Triage paragraph.");
        var hash = MdBlockDigest.Of(FileBlocks, stored);
        var edited = MarkdownPreview.ParseDocument(Features.Replace("Lead.", "Lead.\n\nNew one.\n\nNew two.", StringComparison.Ordinal));

        var remarks = For(edited, Remark("a", stored, hash));

        Assert.Empty(Ids(remarks, Capture));
        Assert.Equal(["a"], Ids(remarks, Triage));
    }

    [Fact]
    public void A_remark_whose_passage_is_gone_is_on_no_card()
    {
        var remarks = For(FileBlocks, Remark("a", IndexOf(FileBlocks, "First paragraph."), "no-such-digest"));

        Assert.Empty(Ids(remarks, Capture));
        Assert.Empty(Ids(remarks, Triage));
    }

    [Fact]
    public void With_two_headings_of_one_anchor_the_first_takes_the_card()
    {
        var blocks = MarkdownPreview.ParseDocument("## Capture\n\nFirst.\n\n## Capture\n\nSecond.\n");

        var remarks = For(blocks, Remark("a", IndexOf(blocks, "Second.")));

        Assert.Empty(Ids(remarks, Capture));
        Assert.Equal(0, remarks.On(Capture)!.HeadingIndex);
    }

    [Fact]
    public void A_heading_inside_a_fence_does_not_end_the_chapter()
    {
        var blocks = MarkdownPreview.ParseDocument("## Capture\n\n```md\n## Not a chapter\n```\n\nAfter the fence.\n");

        var remarks = For(blocks, Remark("a", IndexOf(blocks, "After the fence.")));

        Assert.Equal(["a"], Ids(remarks, Capture));
    }

    [Fact]
    public void A_resolved_remark_is_not_counted_open()
    {
        var remarks = For(
            FileBlocks,
            Remark("open", IndexOf(FileBlocks, "First paragraph.")),
            Remark("done", IndexOf(FileBlocks, "Second paragraph.")) with { Resolved = true });

        var chapter = remarks.On(Capture)!;

        Assert.Equal(1, chapter.Open);
        Assert.Equal(1, chapter.Resolved);
    }

    [Fact]
    public void A_draft_nobody_typed_into_is_not_counted()
    {
        var remarks = For(
            FileBlocks,
            Remark("said", IndexOf(FileBlocks, "First paragraph.")),
            Remark("draft", IndexOf(FileBlocks, "Capture")) with { Body = " " },
            Remark("done-draft", IndexOf(FileBlocks, "Second paragraph.")) with { Body = "", Resolved = true });

        var chapter = remarks.On(Capture)!;

        Assert.Equal(1, chapter.Open);
        Assert.Equal(0, chapter.Resolved);
    }

    [Fact]
    public void A_read_only_card_leaves_a_draft_out_of_its_thread()
    {
        var remarks = For(
            FileBlocks,
            Remark("said", IndexOf(FileBlocks, "First paragraph.")),
            Remark("draft", IndexOf(FileBlocks, "Capture")) with { Body = "" });

        Assert.Equal(["said"], Ids(remarks, Capture));
    }

    [Fact]
    public void A_writable_card_keeps_a_draft_in_its_thread_to_type_into()
    {
        var remarks = new DomainChapterRemarks
        {
            Files = [new DomainRemarkedFile(Path, FileBlocks, [Remark("draft", IndexOf(FileBlocks, "Capture")) with { Body = "" }])],
            OnAdd = EventCallback.Factory.Create<DomainRemarkStart>(new object(), () => { }),
        };

        Assert.Equal(["draft"], Ids(remarks, Capture));
    }

    /// <summary>A heading holding a link: its card's reference carries the anchor the
    /// heading has as written, which the parsed heading's words do not spell.</summary>
    [Fact]
    public void A_heading_holding_a_link_is_found_by_the_anchor_its_card_carries()
    {
        const string text = "# Features\n\n## See [Task](work.md#task)\n\nLinked paragraph.\n";
        var blocks = MarkdownPreview.ParseDocument(text);
        var file = DomainUnits.Parse(text, Path);
        var reference = file.ReferenceTo(Assert.Single(file.Chapters));
        var remarks = new DomainChapterRemarks
        {
            Files = [new DomainRemarkedFile(Path, blocks, [Remark("a", IndexOf(blocks, "Linked paragraph."))], text)]
        };

        Assert.Equal(["a"], Ids(remarks, reference));
    }

    [Fact]
    public void A_files_own_card_carries_what_no_excluded_chapter_does()
    {
        var remarks = For(
            FileBlocks,
            Remark("title", IndexOf(FileBlocks, "Features")),
            Remark("lead", IndexOf(FileBlocks, "Lead.")),
            Remark("capture", IndexOf(FileBlocks, "First paragraph.")),
            Remark("triage", IndexOf(FileBlocks, "Triage paragraph.")));

        var file = remarks.On(".devbook/domain/devbook/features.md", [Capture])!;

        Assert.Equal(["title", "lead", "triage"], file.Comments.Select(comment => comment.Id));
        Assert.Equal(IndexOf(FileBlocks, "Features"), file.HeadingIndex);
    }

    /// <summary>An anchor lands on the first heading that has it, so a chapter named as the
    /// title is the whole file: its card stands for the file's own.</summary>
    [Fact]
    public void A_file_whose_chapter_shares_its_title_leaves_every_remark_to_that_chapter()
    {
        var blocks = MarkdownPreview.ParseDocument("# Capture\n\nLead.\n\n## Capture\n\nInside.\n");
        var remarks = For(blocks, Remark("lead", IndexOf(blocks, "Lead.")), Remark("inside", IndexOf(blocks, "Inside.")));

        Assert.Null(remarks.On(".devbook/domain/devbook/features.md", [Capture]));
        Assert.Equal(["lead", "inside"], Ids(remarks, Capture));
    }

    [Fact]
    public void A_file_without_a_title_leaves_its_first_chapters_remarks_to_that_chapter()
    {
        var blocks = MarkdownPreview.ParseDocument("## Capture\n\nInside.\n\n## Triage\n\nAfter.\n");
        var remarks = For(blocks, Remark("inside", IndexOf(blocks, "Inside.")), Remark("after", IndexOf(blocks, "After.")));

        Assert.Equal(["after"], remarks.On(".devbook/domain/devbook/features.md", [Capture])!.Comments.Select(comment => comment.Id));
    }

    [Fact]
    public void An_empty_file_has_no_card() =>
        Assert.Null(For([]).On(".devbook/domain/devbook/features.md"));

    private const string Passages = """
        # Features

        Words above every chapter.

        ## Capture

        ```meta
        type: feature
        related: [secret-reference]
        ```

        Write a **task** down with `Enter`, and
        read [the guide](https://example.com).

        ```annotation
        body: nobody quotes this
        ```

        - Keep it short.
        - Keep it whole.

        Keep it short. Then stop.

        ### Quick capture

        One line.

        ## Triage

        Only Triage says this.
        """;

    private static readonly IReadOnlyList<MdBlock> PassageBlocks = MarkdownPreview.ParseDocument(Passages);

    /// <summary>Where a remark started from words selected on Capture's card goes. A line
    /// break in the words is where the page draws a new passage.</summary>
    [Theory]
    [InlineData("down with Enter", "Write a task down with Enter")]
    [InlineData("  Enter, and \n  read the\u00a0guide ", "Write a task down with Enter")]
    [InlineData("Keep it short.", "Keep it short.\nKeep it whole.")]
    [InlineData("Keep it short.\nKeep it whole.", "Keep it short.\nKeep it whole.")]
    [InlineData("Then stop.\nQuick capture\nOne", "Keep it short. Then stop.")]
    [InlineData("Then stop.\nBuilds on\nNothing", "Keep it short. Then stop.")]
    [InlineData("short.\nKeep it", "Keep it short.\nKeep it whole.")]
    [InlineData("whole.\nKeep it", "Keep it short.\nKeep it whole.")]
    [InlineData("stop.\nQuick", "Keep it short. Then stop.")]
    [InlineData("One line.", "One line.")]
    [InlineData("Keep it short.\nBuilds on", "Capture")]
    [InlineData("Builds on\nNothing", "Capture")]
    [InlineData("Only Triage says this.", "Capture")]
    [InlineData("Words above every chapter.", "Capture")]
    [InlineData("secret-reference", "Capture")]
    [InlineData("nobody quotes this", "Capture")]
    [InlineData(" ", "Capture")]
    [InlineData(null, "Capture")]
    public void A_remark_on_selected_words_goes_on_the_first_block_of_the_chapter_that_holds_them(string? words, string blockStart)
    {
        var start = For(PassageBlocks).StartOn(Capture, words);

        Assert.NotNull(start);
        Assert.Equal(Path, start.Path);
        Assert.StartsWith(blockStart, MdBlockDigest.TextOf(PassageBlocks[start.Start.BlockIndex]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Builds on", "Builds on")]
    [InlineData("One line.", "One line.")]
    [InlineData(" ", null)]
    [InlineData(null, null)]
    public void A_remark_quotes_the_selected_words_whether_or_not_a_block_holds_them(string? words, string? quote) =>
        Assert.Equal(quote, For(PassageBlocks).StartOn(Capture, words)?.Start.Quote);

    [Fact]
    public void No_remark_starts_on_a_chapter_the_page_has_no_file_or_heading_for()
    {
        Assert.Null(For(PassageBlocks).StartOn(".devbook/domain/devbook/features.md#gone", "One line."));
        Assert.Null(For(PassageBlocks).StartOn(".devbook/domain/devbook/other.md", "One line."));
    }

    private static DomainChapterRemarks For(IReadOnlyList<MdBlock> blocks, params MarkdownComment[] comments) =>
        new() { Files = [new DomainRemarkedFile(Path, blocks, comments)] };

    private static IReadOnlyList<string> Ids(DomainChapterRemarks remarks, string reference) =>
        [.. (remarks.On(reference)?.Comments ?? []).Select(comment => comment.Id)];

    private static int IndexOf(IReadOnlyList<MdBlock> blocks, string text) =>
        blocks.Select((block, index) => (block, index)).First(pair => MdBlockDigest.TextOf(pair.block) == text).index;

    private static MarkdownComment Remark(string id, int index, string? hash = null) =>
        new(id, index, "Said.", BlockHash: hash);
}
