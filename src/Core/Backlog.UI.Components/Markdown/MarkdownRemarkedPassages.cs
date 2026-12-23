using Backlog.SharedKernel.Markdown;

namespace Backlog.UI.Components.Markdown;

/// <summary>
/// A file's remarks drawn away from the file: only the remarked passages, each with its
/// thread, in file order, each remark renumbered onto its block's place and mapped back,
/// so a new remark lands where the raw view would put it.
/// </summary>
/// <remarks>Rules: .devbook/domain/devbook/requirements.md#requirement-a-decision-records-remarks-show-in-its-parts,
/// .devbook/domain/devbook/requirements.md#requirement-a-card-carries-the-remarks-of-its-chapter</remarks>
/// <param name="Blocks">The remarked blocks, in file order.</param>
/// <param name="Comments">Every remark, its index renumbered onto <paramref name="Blocks"/>;
/// one whose block is gone keeps an index past the end, so it shows as orphaned.</param>
/// <param name="FileIndices">For each of <paramref name="Blocks"/>, its index in the file.</param>
public sealed record MarkdownRemarkedPassages(
    IReadOnlyList<MdBlock> Blocks,
    IReadOnlyList<MarkdownComment> Comments,
    IReadOnlyList<int> FileIndices)
{
    public static MarkdownRemarkedPassages None { get; } = new([], [], []);

    /// <summary>The remarks of a file whose blocks are <paramref name="fileBlocks"/>.
    /// A remark with a block digest follows it, as the read view would; one without
    /// keeps its index.</summary>
    public static MarkdownRemarkedPassages For(IReadOnlyList<MdBlock> fileBlocks, IReadOnlyList<MarkdownComment> comments)
    {
        ArgumentNullException.ThrowIfNull(fileBlocks);
        ArgumentNullException.ThrowIfNull(comments);

        if (comments.Count == 0) return None;

        var anchors = comments.Select(comment => (Comment: comment, Index: AnchorOf(fileBlocks, comment))).ToList();
        var indices = anchors.Select(anchor => anchor.Index).OfType<int>().Distinct().Order().ToList();
        var placeOf = indices.Select((index, place) => (index, place)).ToDictionary(pair => pair.index, pair => pair.place);

        return new MarkdownRemarkedPassages(
            [.. indices.Select(index => fileBlocks[index])],
            [.. anchors.Select(anchor => anchor.Comment with { BlockIndex = anchor.Index is { } index ? placeOf[index] : indices.Count })],
            indices);
    }

    /// <summary>The file's block index for a place in <see cref="Blocks"/>; a place
    /// past the end, an orphan's, comes back as it is.</summary>
    public int FileIndexOf(int place) => place >= 0 && place < FileIndices.Count ? FileIndices[place] : place;

    /// <summary>The index in <paramref name="blocks"/> of the block <paramref name="comment"/>
    /// hangs off, or null for an orphan: its digest matches no block, or, without one,
    /// its index is out of range.</summary>
    public static int? AnchorOf(IReadOnlyList<MdBlock> blocks, MarkdownComment comment)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(comment);

        if (comment.BlockHash is { } hash)
        {
            // Outward from the stored index, nearest first and the earlier block on a
            // tie, as MarkdownView searches: a repeated passage then anchors to the
            // same copy in both views.
            var start = Math.Clamp(comment.BlockIndex, 0, Math.Max(0, blocks.Count - 1));
            for (var distance = 0; distance < blocks.Count; distance++)
            {
                var before = start - distance;
                var after = start + distance;
                if (before >= 0 && string.Equals(MdBlockDigest.Of(blocks[before]), hash, StringComparison.Ordinal)) return before;
                if (after < blocks.Count && string.Equals(MdBlockDigest.Of(blocks[after]), hash, StringComparison.Ordinal)) return after;
            }

            return null;
        }

        return comment.BlockIndex >= 0 && comment.BlockIndex < blocks.Count ? comment.BlockIndex : null;
    }
}
