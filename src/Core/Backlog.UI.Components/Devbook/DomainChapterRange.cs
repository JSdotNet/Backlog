using Backlog.SharedKernel.Markdown;
using Backlog.UI.Components.Markdown;

namespace Backlog.UI.Components.Devbook;

/// <summary>
/// The blocks of one chapter in its file's block list: from its heading up to, not
/// including, the next heading of the same or a higher level, or the file's end, so a
/// chapter holds its sub-chapters. A heading inside a fence is the fence's text, not a
/// heading, and ends nothing.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-card-carries-the-remarks-of-its-chapter</remarks>
/// <param name="Heading">The heading's index in the file's blocks.</param>
/// <param name="End">The index just past the chapter's last block.</param>
public readonly record struct DomainChapterRange(int Heading, int End)
{
    /// <summary>The chapter of <paramref name="blocks"/> whose heading has
    /// <paramref name="anchor"/>, compared without case; the first such heading when two
    /// share it, as a link to the anchor would land. Null when no heading has it.</summary>
    /// <param name="lines">The lines <paramref name="blocks"/> were parsed from, when the
    /// caller has them: a heading's anchor is then taken from its line as written, the
    /// way <see cref="DomainUnits"/> gives a card's chapter its anchor, so a heading
    /// holding a link or an entity is found by the reference the card carries.</param>
    public static DomainChapterRange? In(IReadOnlyList<MdBlock> blocks, string anchor, IReadOnlyList<string>? lines = null)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        if (string.IsNullOrEmpty(anchor)) return null;

        for (var index = 0; index < blocks.Count; index++)
        {
            if (blocks[index] is not MdHeading heading
                || !string.Equals(AnchorOf(heading, lines), anchor, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var end = index + 1;
            while (end < blocks.Count && !(blocks[end] is MdHeading next && next.Level <= heading.Level)) end++;
            return new DomainChapterRange(index, end);
        }

        return null;
    }

    /// <summary>All of <paramref name="blocks"/>, starting at the title; null for an empty file.</summary>
    public static DomainChapterRange? Whole(IReadOnlyList<MdBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        return blocks.Count > 0 ? new DomainChapterRange(0, blocks.Count) : null;
    }

    /// <summary>The heading's anchor from its line as written when that line is known
    /// and is a <c>#</c> heading, else from its text as parsed.</summary>
    private static string AnchorOf(MdHeading heading, IReadOnlyList<string>? lines) =>
        lines is not null && heading.Source.IsKnown && heading.Source.StartLine < lines.Count
            && DomainUnits.AnchorOfHeadingLine(lines[heading.Source.StartLine]) is { } written
            ? written
            : HeadingAnchor.Of(MarkdownRender.PlainText(heading.Content));

    /// <summary>Whether the block at <paramref name="index"/> belongs to the chapter.</summary>
    public bool Contains(int index) => index >= Heading && index < End;
}
