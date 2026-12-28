namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// A file's remarks as a decision record's parts view and a Domain view card draw them:
/// only the remarked passages, each remark renumbered onto its passage's place among
/// them, and a place mapped back to the file's block — anchored the way the raw view
/// anchors them.
/// </summary>
public sealed class MarkdownRemarkedPassagesTests
{
    private static readonly IReadOnlyList<MdBlock> FileBlocks = MarkdownPreview.ParseDocument(
        "# ADR 0001: X\n\nFirst.\n\nSecond.\n\nThird.\n\nFourth.\n");

    [Fact]
    public void Remarks_on_blocks_apart_are_renumbered_onto_their_places()
    {
        var remarks = MarkdownRemarkedPassages.For(FileBlocks, [Remark("a", 4), Remark("b", 1)]);

        Assert.Equal([1, 4], remarks.FileIndices);
        Assert.Equal(["First.", "Fourth."], remarks.Blocks.Select(MdBlockDigest.TextOf));
        Assert.Equal(1, remarks.Comments.Single(comment => comment.Id == "a").BlockIndex);
        Assert.Equal(0, remarks.Comments.Single(comment => comment.Id == "b").BlockIndex);
    }

    /// <summary>A mark drawn without its note leads nowhere.</summary>
    [Theory]
    [InlineData("Marked.[^1]")]
    [InlineData("- One\n  - Marked.[^1]")]
    [InlineData("> Marked.[^1]")]
    [InlineData("| A |\n| --- |\n| Marked.[^1] |")]
    public void A_remarked_passage_with_a_footnote_brings_the_notes(string passage)
    {
        var file = MarkdownPreview.ParseDocument($"Plain.\n\n{passage}\n\nAfter.\n\n[^1]: The note.\n");

        var remarks = MarkdownRemarkedPassages.For(file, [Remark("a", 1), Remark("gone", 99)]);

        Assert.Equal([1, 3], remarks.FileIndices);
        Assert.IsType<MdFootnotes>(remarks.Blocks[^1]);
        Assert.Equal([0, 2], remarks.Comments.Select(comment => comment.BlockIndex));
    }

    [Fact]
    public void A_remarked_passage_without_a_footnote_brings_no_notes()
    {
        var file = MarkdownPreview.ParseDocument("Plain.\n\nMarked.[^1]\n\n[^1]: The note.\n");

        Assert.Equal([0], MarkdownRemarkedPassages.For(file, [Remark("a", 0)]).FileIndices);
    }

    [Fact]
    public void A_place_maps_back_to_the_files_block()
    {
        var remarks = MarkdownRemarkedPassages.For(FileBlocks, [Remark("a", 4), Remark("b", 1)]);

        Assert.Equal(1, remarks.FileIndexOf(0));
        Assert.Equal(4, remarks.FileIndexOf(1));
    }

    [Fact]
    public void A_remark_follows_its_passage_by_digest_after_an_edit_above_it()
    {
        var hash = MdBlockDigest.Of(FileBlocks, 2);
        var edited = MarkdownPreview.ParseDocument("# ADR 0001: X\n\nNew paragraph.\n\nFirst.\n\nSecond.\n\nThird.\n\nFourth.\n");

        var remarks = MarkdownRemarkedPassages.For(edited, [Remark("a", 2, hash)]);

        Assert.Equal([3], remarks.FileIndices);
        Assert.Equal("Second.", MdBlockDigest.TextOf(Assert.Single(remarks.Blocks)));
        Assert.Equal(0, Assert.Single(remarks.Comments).BlockIndex);
    }

    [Fact]
    public void A_repeated_passage_anchors_to_the_copy_nearest_the_stored_index()
    {
        var file = MarkdownPreview.ParseDocument("# X\n\nNone.\n\nA.\n\nB.\n\nC.\n\nNone.\n");
        var hash = MdBlockDigest.Of(file, 1);

        var remarks = MarkdownRemarkedPassages.For(file, [Remark("a", 4, hash)]);

        Assert.Equal([5], remarks.FileIndices);
    }

    [Fact]
    public void A_remark_whose_passage_is_gone_stays_an_orphan()
    {
        var remarks = MarkdownRemarkedPassages.For(FileBlocks, [Remark("kept", 1), Remark("gone", 2, "no-such-digest"), Remark("past", 40)]);

        Assert.Equal([1], remarks.FileIndices);
        Assert.Equal(0, remarks.Comments.Single(comment => comment.Id == "kept").BlockIndex);
        Assert.All(remarks.Comments.Where(comment => comment.Id != "kept"), orphan => Assert.True(orphan.BlockIndex >= remarks.Blocks.Count));
        Assert.Equal(3, remarks.Comments.Count);
    }

    [Fact]
    public void No_remarks_draw_no_passages() =>
        Assert.Same(MarkdownRemarkedPassages.None, MarkdownRemarkedPassages.For(FileBlocks, []));

    private static MarkdownComment Remark(string id, int index, string? hash = null) =>
        new(id, index, "Said.", BlockHash: hash);
}
