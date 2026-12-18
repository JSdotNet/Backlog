using System.Text;

using Backlog.Modules.Devbook.Abstractions;
using Backlog.SharedKernel.Markdown;
using Backlog.SharedKernel.Metadata;

namespace Backlog.Modules.Devbook.Adapters.Mcp;

/// <summary>
/// A chapter as the two reading modes see it, and the notes that hang off it.
/// Both modes answer with the file's own bytes: the parse decides where a block
/// starts and stops, never how it is spelled, so a session's edit is no reformat.
/// </summary>
internal static class ChapterReading
{
    /// <summary>
    /// The devbook convention's own note fence, written by the devbook plugin and
    /// never by this app (local ADR 0012 §6); recognised only to leave it out of an
    /// ordinary read.
    /// </summary>
    internal const string AnnotationFenceLanguage = "annotation";

    /// <summary>
    /// The notes on a chapter left on <paramref name="branch"/> (null: the default
    /// branch): live and not drafts. Any spelling of the path works, the store
    /// canonicalizing it (<see cref="DevbookChapterKey.Canonical"/>).
    /// </summary>
    /// <remarks>Rule: .devbook/domain/devbook/domain.invariants.md#invariant-a-draft-stays-on-this-device</remarks>
    internal static IReadOnlyList<DevbookAnnotation> Notes(
        IDevbookAnnotationStore store,
        string? repositoryAlias,
        string chapterPath,
        string? branch) =>
        [
            .. store.List(repositoryAlias, chapterPath, branch)
                .Where(note => !note.IsDraft)
                .OrderBy(note => note.BlockIndex)
                .ThenBy(note => note.CreatedAt)
        ];

    /// <summary>
    /// The chapter, in one mode or the other. <paramref name="review"/> decides what is
    /// emitted, never what is numbered, so a note's block index means the same to a
    /// session and to the panel. Outside review only <c>meta</c> and <c>annotation</c>
    /// fences are left out.
    /// </summary>
    internal static ChapterPayload Build(
        string repositoryId,
        string repositoryAlias,
        string contextKey,
        string chapterPath,
        string? markdown,
        bool review,
        IReadOnlyList<DevbookAnnotation> notes,
        IReadOnlyList<string>? demosBesidePage = null,
        Func<string, bool?>? demoExists = null)
    {
        var text = markdown ?? string.Empty;
        var blocks = MarkdownPreview.ParseDocument(text);
        var segments = ChapterSource.Lines(text);

        var emitted = new List<ChapterBlockPayload>(blocks.Count);

        for (var index = 0; index < blocks.Count; index++)
        {
            var block = blocks[index];

            if (!review && IsPrivateFence(block)) continue;

            // Both ends null together for a block the parse read from no lines —
            // the footnote block, collected from definitions scattered through
            // the body. Saying so out loud rather than answering 0 to 0, which a
            // caller cannot tell from a real empty block at the top of the file.
            emitted.Add(new ChapterBlockPayload(
                index,
                Kind(block),
                block.Source.IsKnown ? block.Source.StartLine : null,
                block.Source.IsKnown ? block.Source.EndLineExclusive : null,
                Language(block),
                review ? [.. notes.Where(note => note.BlockIndex == index).Select(Projections.Note)] : []));
        }

        // A note whose block has gone still has to land somewhere. Showing it at
        // the end says it is adrift, which is what MarkdownView already does with
        // one rather than dropping it — a lost note is worse than a stray one.
        var orphans = review
            ? notes
                .Where(note => note.BlockIndex < 0 || note.BlockIndex >= blocks.Count)
                .Select(Projections.Note)
                .ToList()
            : [];

        return new ChapterPayload(
            repositoryId,
            repositoryAlias,
            contextKey,
            chapterPath,
            review,
            review ? WithNotes(text, segments, blocks, notes) : WithoutPrivateFences(text, segments, blocks),
            blocks.Count,
            emitted,
            orphans,
            ChapterDemos.Of(blocks, demosBesidePage ?? [], demoExists ?? (_ => null)));
    }

    /// <summary>
    /// The file, minus the lines its <c>meta</c> and <c>annotation</c> fences
    /// occupy. Nothing else is touched — not the blank lines that surrounded a
    /// removed fence, not a trailing space, not a line ending. A cut, not a
    /// rewrite.
    /// </summary>
    private static string WithoutPrivateFences(
        string text,
        IReadOnlyList<string> segments,
        IReadOnlyList<MdBlock> blocks)
    {
        var cuts = blocks
            .Where(block => IsPrivateFence(block) && block.Source.IsKnown)
            .Select(block => block.Source)
            .ToList();

        if (cuts.Count == 0) return text;

        var builder = new StringBuilder(text.Length);
        var next = 0;

        for (var line = 0; line < segments.Count; line++)
        {
            // The cuts arrive in source order and never overlap, so one cursor
            // walks them: past the current cut, take the next; inside it, skip.
            while (next < cuts.Count && line >= cuts[next].EndLineExclusive) next++;

            if (next < cuts.Count && line >= cuts[next].StartLine) continue;

            builder.Append(segments[line]);
        }

        return builder.ToString();
    }

    /// <summary>
    /// The file, unmodified, with each note spliced in after the last line of the
    /// block its <c>BlockIndex</c> names. A note past the end of the parse, or on the
    /// footnote block (which names no lines), goes at the end.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-remark-whose-passage-has-gone-is-never-dropped</remarks>
    private static string WithNotes(
        string text,
        IReadOnlyList<string> segments,
        IReadOnlyList<MdBlock> blocks,
        IReadOnlyList<DevbookAnnotation> notes)
    {
        if (notes.Count == 0) return text;

        var newline = ChapterSource.Newline(text);
        var anchored = new Dictionary<int, List<DevbookAnnotation>>();
        var trailing = new List<DevbookAnnotation>();

        foreach (var note in notes)
        {
            var block = note.BlockIndex >= 0 && note.BlockIndex < blocks.Count ? blocks[note.BlockIndex] : null;

            if (block is null || !block.Source.IsKnown)
            {
                trailing.Add(note);
                continue;
            }

            var after = block.Source.EndLineExclusive - 1;

            if (!anchored.TryGetValue(after, out var here)) anchored[after] = here = [];

            here.Add(note);
        }

        var builder = new StringBuilder(text.Length);

        for (var line = 0; line < segments.Count; line++)
        {
            builder.Append(segments[line]);

            if (!anchored.TryGetValue(line, out var here)) continue;

            Splice(builder, here, newline);
        }

        Splice(builder, trailing, newline);

        return builder.ToString();
    }

    /// <summary>Writes a run of notes at the cursor, ending the line under them
    /// first where the file did not. A file with no final newline gains one when
    /// a note is spliced onto its last block — the alternative is a marker
    /// welded onto the author's last sentence.</summary>
    private static void Splice(StringBuilder builder, List<DevbookAnnotation> notes, string newline)
    {
        if (notes.Count == 0) return;

        if (builder.Length > 0 && builder[^1] != '\n') builder.Append(newline);

        foreach (var note in notes)
        {
            ChapterNoteMarkup.Append(builder, note, newline);
        }
    }

    /// <summary>What kind of block this is, in the vocabulary the payload
    /// publishes. A classification, never a serialization — the block's text
    /// comes from the file.</summary>
    internal static string Kind(MdBlock block) => block switch
    {
        MdHeading => "heading",
        MdParagraph => "paragraph",
        MdList => "list",
        MdQuote => "quote",
        MdCode => "code",
        MdDivider => "divider",
        MdTable => "table",
        MdFootnotes => "footnotes",
        MdSubItem => "sub-item",
        _ => "block"
    };

    /// <summary>A code fence's language, and null for every other block. What
    /// tells a caller that a <c>mermaid</c> block is a diagram and a <c>meta</c>
    /// block is a record.</summary>
    internal static string? Language(MdBlock block) =>
        block is MdCode { Language.Length: > 0 } code ? code.Language.Trim() : null;

    /// <summary>A fence an ordinary read leaves out: the chapter's own metadata
    /// record, and the devbook convention's review note. Asked of
    /// <see cref="MetadataReader"/> rather than compared against a literal, so the
    /// one place that decides what a <c>meta</c> block is keeps deciding it.</summary>
    private static bool IsPrivateFence(MdBlock block) =>
        block is MdCode code
        && (MetadataReader.IsMetaBlock(code.Language)
            || code.Language.Trim().Equals(AnnotationFenceLanguage, StringComparison.OrdinalIgnoreCase));
}
