using System.Text;

using Backlog.SharedKernel.Markdown;
using Backlog.SharedKernel.Metadata;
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

    /// <summary>The first block of the chapter that holds <paramref name="words"/>, read as
    /// plain text with whitespace folded; the heading when none does, as with words the
    /// page composed. A <c>meta</c> or <c>annotation</c> fence holds none.</summary>
    /// <param name="words">The selected words, a line break where the page draws a new
    /// passage. Words that run over several blocks go to the one they start in. Where the
    /// page draws something of its own in between, that is the block holding their first
    /// line, and the heading when more than one does.</param>
    public int BlockHolding(IReadOnlyList<MdBlock> blocks, string? words)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        if (string.IsNullOrWhiteSpace(words)) return Heading;

        var chapter = new StringBuilder();
        var texts = new List<(int Index, int Start, string Text)>();
        for (var index = Heading; index < End; index++)
        {
            if (IsRecord(blocks[index])
                || Folded(MdBlockDigest.TextOf(blocks[index])) is not { Length: > 0 } text)
            {
                continue;
            }

            texts.Add((index, chapter.Length, text));
            chapter.Append(text).Append(' ');
        }

        var whole = Folded(words);
        if (Holding(whole) is [var first, ..]) return first;

        var at = chapter.ToString().IndexOf(whole, StringComparison.Ordinal);
        if (at >= 0) return texts.Last(block => block.Start <= at).Index;

        return Holding(Folded(words.Trim().Split('\n')[0])) is [var only] ? only : Heading;

        List<int> Holding(string said) =>
            [.. texts.Where(block => block.Text.Contains(said, StringComparison.Ordinal)).Select(block => block.Index)];
    }

    private static bool IsRecord(MdBlock block) =>
        block is MdCode code
        && (string.Equals(code.Language.Trim(), MetadataReader.FenceLanguage, StringComparison.OrdinalIgnoreCase)
            || DevbookAnnotationFence.IsAnnotationBlock(code.Language));

    private static string Folded(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Whether the block at <paramref name="index"/> belongs to the chapter.</summary>
    public bool Contains(int index) => index >= Heading && index < End;
}
