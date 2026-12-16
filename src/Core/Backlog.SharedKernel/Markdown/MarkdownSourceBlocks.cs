using System.Text;

namespace Backlog.SharedKernel.Markdown;

/// <summary>
/// A markdown body cut into the pieces a live editor edits one at a time: each
/// block the parse read, and the lines between blocks that no block claims.
/// <para>
/// <see cref="MarkdownPreview"/> is lossy, so the untouched blocks are written back as
/// the author's own bytes, cut along <see cref="MdBlock.Source"/>; nothing here writes
/// markdown. A line keeps its own terminator, the same cut <c>ChapterSource</c> in the
/// MCP adapter makes, so a span indexes both.
/// </para>
/// </summary>
public static class MarkdownSourceBlocks
{
    /// <summary>
    /// The body as segments: every line in exactly one, in the order the lines
    /// came, joining back to <paramref name="body"/> byte for byte. Parsed once, whole,
    /// with <see cref="MarkdownPreview.ParseDocument"/>, so a segment renders as in the
    /// document: footnote numbers and task indexes count from the whole body.
    /// </summary>
    public static MdSourceDocument Split(string? body)
    {
        body ??= string.Empty;
        return Split(body, MarkdownPreview.ParseDocument(body));
    }

    /// <summary>
    /// The cut along <paramref name="blocks"/>' spans, for a parse the caller
    /// already has. Fails safe: a span that overlaps, runs backwards, runs past the end,
    /// or a block other than the footnote list with none, makes the whole body one
    /// <see cref="MdSourceSegmentKind.Unclaimed"/> segment, so no keystroke loses a line.
    /// </summary>
    internal static MdSourceDocument Split(string body, IReadOnlyList<MdBlock> blocks)
    {
        var lines = Lines(body);
        var newline = Newline(body);
        var footnotes = blocks.OfType<MdFootnotes>().LastOrDefault();
        var flow = blocks.Where(block => block is not MdFootnotes).ToList();

        if (!Consistent(flow, lines.Count))
        {
            return new MdSourceDocument(
                body,
                newline,
                [new MdSourceSegment(MdSourceSegmentKind.Unclaimed, new MdSourceSpan(0, lines.Count), body, null)],
                null);
        }

        var segments = new List<MdSourceSegment>();
        var cursor = 0;

        foreach (var block in flow)
        {
            AddGaps(segments, lines, cursor, block.Source.StartLine);
            segments.Add(new MdSourceSegment(MdSourceSegmentKind.Block, block.Source, Join(lines, block.Source), block));
            cursor = block.Source.EndLineExclusive;
        }

        AddGaps(segments, lines, cursor, lines.Count);

        return new MdSourceDocument(body, newline, segments, footnotes);
    }

    /// <summary>
    /// <paramref name="body"/> with the lines <paramref name="lines"/> names
    /// replaced by <paramref name="typed"/>, and every other byte its own. The
    /// typed <c>\n</c>s are written as the document's <see cref="Newline"/>, and the
    /// span's own last terminator is kept, so replacing a segment with its
    /// <see cref="MdSourceSegment.Editable"/> text changes nothing.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The span names no line, or
    /// a line the body does not have.</exception>
    public static string Replace(string body, MdSourceSpan lines, string typed)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(typed);

        var all = Lines(body);
        if (!lines.IsKnown || lines.StartLine < 0 || lines.EndLineExclusive > all.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lines),
                lines,
                $"The body has {all.Count} lines; the span must name at least one of them.");
        }

        var last = all[lines.EndLineExclusive - 1];
        var terminator = last.EndsWith("\r\n", StringComparison.Ordinal) ? "\r\n"
            : last.EndsWith('\n') ? "\n"
            : string.Empty;

        var builder = new StringBuilder(body.Length + typed.Length);

        for (var index = 0; index < lines.StartLine; index++) builder.Append(all[index]);

        builder.Append(typed.Replace("\r\n", "\n").Replace("\n", Newline(body)));
        builder.Append(terminator);

        for (var index = lines.EndLineExclusive; index < all.Count; index++) builder.Append(all[index]);

        return builder.ToString();
    }

    /// <summary>
    /// The body's lines, each carrying the newline that ended it. Concatenating
    /// them is the body, exactly — including a final line with no terminator,
    /// and including a lone <c>\r</c>, which the parser does not treat as a line
    /// break either.
    /// </summary>
    public static IReadOnlyList<string> Lines(string body)
    {
        ArgumentNullException.ThrowIfNull(body);

        var segments = new List<string>();
        var start = 0;

        for (var index = 0; index < body.Length; index++)
        {
            if (body[index] != '\n') continue;

            segments.Add(body[start..(index + 1)]);
            start = index + 1;
        }

        // The tail after the last newline, which is empty when the body ends on
        // one. Added either way: the parser's own Split produces that empty line
        // too, and a list one shorter would knock every later index out.
        segments.Add(body[start..]);

        return segments;
    }

    /// <summary>The line ending this document uses, for anything spliced into
    /// it. A file written with <c>\r\n</c> gets <c>\r\n</c> back rather than a
    /// few stray Unix lines in the middle of it.</summary>
    public static string Newline(string body)
    {
        ArgumentNullException.ThrowIfNull(body);
        return body.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
    }

    /// <summary>Whether the spans run forward over lines the body has, each
    /// starting at or after the end of the one before — the property
    /// <c>MarkdownSourceSpanTests</c> pins on the parser, checked again here
    /// because the round trip depends on it rather than on the parser's
    /// promise.</summary>
    private static bool Consistent(IReadOnlyList<MdBlock> flow, int lineCount)
    {
        var cursor = 0;

        foreach (var block in flow)
        {
            var span = block.Source;
            if (!span.IsKnown || span.StartLine < cursor || span.EndLineExclusive > lineCount) return false;

            cursor = span.EndLineExclusive;
        }

        return true;
    }

    /// <summary>
    /// The lines between two blocks, as runs of their own: each run of blank
    /// lines one <see cref="MdSourceSegmentKind.Blank"/>, each run of the rest —
    /// the <c>[^label]:</c> definitions the parser lifts out of the flow — one
    /// <see cref="MdSourceSegmentKind.Unclaimed"/>. Blank is the parser's blank:
    /// a line that is nothing but whitespace.
    /// </summary>
    private static void AddGaps(List<MdSourceSegment> segments, IReadOnlyList<string> lines, int from, int to)
    {
        var start = from;

        while (start < to)
        {
            var blank = IsBlank(lines[start]);
            var end = start + 1;
            while (end < to && IsBlank(lines[end]) == blank) end++;

            var span = new MdSourceSpan(start, end);
            segments.Add(new MdSourceSegment(
                blank ? MdSourceSegmentKind.Blank : MdSourceSegmentKind.Unclaimed,
                span,
                Join(lines, span),
                null));

            start = end;
        }
    }

    private static bool IsBlank(string line) => string.IsNullOrWhiteSpace(line);

    private static string Join(IReadOnlyList<string> lines, MdSourceSpan span)
    {
        var builder = new StringBuilder();

        for (var index = span.StartLine; index < span.EndLineExclusive; index++)
        {
            builder.Append(lines[index]);
        }

        return builder.ToString();
    }
}

/// <summary>What a segment of the source is.</summary>
public enum MdSourceSegmentKind
{
    /// <summary>The lines one block of the parse was read from.</summary>
    Block,

    /// <summary>A run of lines that are empty or nothing but whitespace — the
    /// space between blocks, which holds no caret of its own.</summary>
    Blank,

    /// <summary>A run of lines no block claims and that are not blank: the
    /// <c>[^label]:</c> footnote definitions, or the whole body when its spans
    /// could not be trusted. Shown as raw markdown.</summary>
    Unclaimed
}

/// <summary>
/// One piece of the source: the lines it covers, and their bytes verbatim.
/// </summary>
/// <param name="Kind">What the lines are.</param>
/// <param name="Lines">The lines, indexed the way <see cref="MdSourceSpan"/>
/// indexes them.</param>
/// <param name="Text">The lines' own bytes, each line's terminator included —
/// the segments' texts joined are the body.</param>
/// <param name="Block">The block the parse read from these lines; null for
/// anything but <see cref="MdSourceSegmentKind.Block"/>.</param>
public sealed record MdSourceSegment(MdSourceSegmentKind Kind, MdSourceSpan Lines, string Text, MdBlock? Block)
{
    /// <summary>
    /// The text to edit: <see cref="Text"/> without the newline that ended its last
    /// line, so typing at the end of a paragraph types at the end of its last line.
    /// Counted, not guessed from the last character: a segment of n lines holds n
    /// newlines exactly when its last line has one (the body's final line has none).
    /// </summary>
    public string Editable
    {
        get
        {
            if (Text.Count(character => character == '\n') < Lines.LineCount) return Text;

            return Text.EndsWith("\r\n", StringComparison.Ordinal) ? Text[..^2] : Text[..^1];
        }
    }
}

/// <summary>A body and the segments it was cut into.</summary>
/// <param name="Source">The body, verbatim.</param>
/// <param name="Newline">The line ending the body is written with — see
/// <see cref="MarkdownSourceBlocks.Newline"/>.</param>
/// <param name="Segments">Every line of the body in exactly one segment, in order.</param>
/// <param name="Footnotes">The note list the parse collected, or null when no
/// reference resolved; no segment, since its definitions have no lines of their own.</param>
public sealed record MdSourceDocument(
    string Source,
    string Newline,
    IReadOnlyList<MdSourceSegment> Segments,
    MdFootnotes? Footnotes);
