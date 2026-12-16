using Backlog.SharedKernel.Markdown;
using Backlog.UI.Components.Markdown;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// A decision record's remarks as its parts view draws them: only the passages that
/// carry a remark, each with its thread, in file order. A remark is anchored to a
/// block of the whole file, and the parts view draws no such list. This keeps the
/// remarked blocks, renumbers each remark onto its block's place among them, and maps
/// a place back to the file's block, so a new remark on one of
/// those passages lands where the raw view would put it.
/// </summary>
/// <param name="Blocks">The remarked blocks, in file order.</param>
/// <param name="Comments">Every remark, its index renumbered onto
/// <paramref name="Blocks"/>; one whose block is gone keeps an index past the end, so
/// the read view shows it as orphaned rather than dropping it.</param>
/// <param name="FileIndices">For each of <paramref name="Blocks"/>, its index in the
/// file.</param>
public sealed record DecisionRecordRemarks(
    IReadOnlyList<MdBlock> Blocks,
    IReadOnlyList<MarkdownComment> Comments,
    IReadOnlyList<int> FileIndices)
{
    public static DecisionRecordRemarks None { get; } = new([], [], []);

    /// <summary>The remarks of a file whose blocks are <paramref name="fileBlocks"/>.
    /// A remark with a block digest follows it, as the read view would; one without
    /// keeps its index.</summary>
    public static DecisionRecordRemarks For(IReadOnlyList<MdBlock> fileBlocks, IReadOnlyList<MarkdownComment> comments)
    {
        ArgumentNullException.ThrowIfNull(fileBlocks);
        ArgumentNullException.ThrowIfNull(comments);

        if (comments.Count == 0) return None;

        var anchors = comments.Select(comment => (Comment: comment, Index: AnchorOf(fileBlocks, comment))).ToList();
        var indices = anchors.Select(anchor => anchor.Index).OfType<int>().Distinct().Order().ToList();
        var placeOf = indices.Select((index, place) => (index, place)).ToDictionary(pair => pair.index, pair => pair.place);

        return new DecisionRecordRemarks(
            [.. indices.Select(index => fileBlocks[index])],
            [.. anchors.Select(anchor => anchor.Comment with { BlockIndex = anchor.Index is { } index ? placeOf[index] : indices.Count })],
            indices);
    }

    /// <summary>The file's block index for a place in <see cref="Blocks"/>; a place
    /// past the end, an orphan's, comes back as it is.</summary>
    public int FileIndexOf(int place) => place >= 0 && place < FileIndices.Count ? FileIndices[place] : place;

    private static int? AnchorOf(IReadOnlyList<MdBlock> blocks, MarkdownComment comment)
    {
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
