namespace Backlog.UI.Components.Markdown;

/// <summary>A remark left against one block of a read view (term: .devbook/domain/devbook/domain.md#remark).</summary>
/// <remarks>Anchored to a block index, never a character range, and re-anchored by
/// <see cref="MarkdownComment.BlockHash"/> here, the one place holding the blocks
/// (.devbook/domain/devbook/requirements.md#requirement-a-remark-follows-its-passage).</remarks>
/// <param name="Id">Unique within the view, and what a callback reports.</param>
/// <param name="BlockIndex">Which block of the rendered list it hangs off, from zero. Never
/// rewritten; out of range without a <paramref name="BlockHash"/>, the comment is an orphan
/// (.devbook/domain/devbook/requirements.md#requirement-a-remark-whose-passage-has-gone-is-never-dropped).</param>
/// <param name="Body">What was said.</param>
/// <param name="Author">Who said it. Null for a note to self.</param>
/// <param name="Timestamp">When, already formatted — what "2 hours ago" is, and
/// in what language, belongs to the host.</param>
/// <param name="Resolved">Whether it has been dealt with. A resolved comment
/// stays visible and quiet rather than disappearing.</param>
/// <param name="BlockHash">A digest of what the block said when the comment was
/// made, from <see cref="MdBlockDigest"/>. Given one, <paramref name="BlockIndex"/> is
/// trusted only while the block there still matches. Null anchors by index alone.</param>
/// <param name="Replies">The replies below it, oldest first, already read out of the
/// host's store; <paramref name="Body"/> is then the note's own text alone, and editing
/// it never touches these. Null or empty draws no thread.</param>
/// <param name="Quote">The passage the reader had selected inside the block when
/// the comment was made, as plain text, or null. Drawn above the body clamped to three
/// lines, the whole of it on the title. Context only: it never moves the anchor
/// (.devbook/domain/devbook/requirements.md#requirement-a-remark-keeps-the-passage-the-reader-selected).</param>
public sealed record MarkdownComment(
    string Id,
    int BlockIndex,
    string Body,
    string? Author = null,
    string? Timestamp = null,
    bool Resolved = false,
    string? BlockHash = null,
    IReadOnlyList<MarkdownCommentReply>? Replies = null,
    string? Quote = null);

/// <summary>
/// What a read view raises when a reader asks to start a remark: the block it goes
/// against, and the words the reader had selected inside that block, if any.
/// </summary>
/// <param name="BlockIndex">Which block of the rendered list, from zero — the
/// remark's anchor.</param>
/// <param name="Quote">The selection, clipped to that block's text, or null when nothing
/// was selected or the host has no selection script. Raw: neither collapsed nor capped;
/// the host shapes it (<c>DevbookAnnotation.QuoteOf</c> sets its length).</param>
public sealed record MarkdownCommentStart(int BlockIndex, string? Quote = null);

/// <summary>
/// What a read view raises when a reader posts a reply to a remark: which remark, and
/// what they said.
/// </summary>
/// <param name="CommentId">The <see cref="MarkdownComment.Id"/> of the remark answered.</param>
/// <param name="Body">The reply as typed, trimmed and never blank: inline Markdown, line
/// breaks kept.</param>
public sealed record MarkdownCommentReplied(string CommentId, string Body);

/// <summary>
/// One reply under a <see cref="MarkdownComment"/>, formatted by the host the way
/// the comment's own timestamp is.
/// </summary>
/// <param name="Author">Who replied, as it should read — "You", a name, or a tool's slug.</param>
/// <param name="Body">What they said: inline Markdown, line breaks kept.</param>
/// <param name="DateTime">The ISO 8601 value as stored, worn as the
/// <c>&lt;time&gt;</c> element's <c>datetime</c>. Null draws no time.</param>
/// <param name="When">When, as a reader reads it — never the raw ISO string.</param>
/// <param name="Title">The full instant, shown on hover.</param>
public sealed record MarkdownCommentReply(
    string? Author,
    string Body,
    string? DateTime = null,
    string? When = null,
    string? Title = null);

/// <summary>Where a read view draws the remarks against its blocks.</summary>
public enum MarkdownCommentLayout
{
    /// <summary>Under the block they belong to, indented and ruled. Closest to
    /// what they are about, and the only shape that works in a narrow column —
    /// but it pushes the body apart, so a heavily annotated document stops
    /// reading as a document.</summary>
    Inline,

    /// <summary>In a column beside the body, each one level with the block it
    /// belongs to where there is room; orphans, remarks and AI proposals alike, stand
    /// level with their stored index, clamped, marked approximate. Without the margin
    /// script the rows stretch.
    /// Rules: .devbook/domain/devbook/requirements.md#requirement-remarks-in-the-margin-never-push-the-chapter-apart,
    /// .devbook/domain/devbook/requirements.md#requirement-margin-remarks-stack-under-their-block-on-a-narrow-window
    /// </summary>
    Margin
}
