using System.Globalization;
using Backlog.Modules.Devbook.Contracts;
using Backlog.UI.Components.Markdown;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// Between the annotation store and the read view: a stored remark as the
/// <see cref="MarkdownComment"/> the view draws, and back to the id the store
/// knows it by. A tool's slug author (<c>claude/chapter-review</c>) passes through
/// unchanged; folded replies are split through <see cref="DevbookNoteReplies.Split"/>.
/// </summary>
/// <remarks>Rule: the author reads as "You" on the machine that wrote it (local ADR 0087 §8).</remarks>
public static class DevbookAnnotationComments
{
    /// <summary>What a remark made on this machine is signed as, and what
    /// <see cref="Comments"/> reads back as "You". The host's one name for its
    /// person, which a subject's state is set by too.</summary>
    public static string LocalAuthor => DevbookLocalAuthor.Name;

    /// <summary>The read view's comments for one chapter's remarks.</summary>
    public static IReadOnlyList<MarkdownComment> Comments(IReadOnlyList<DevbookAnnotation> annotations, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(annotations);

        var now = (time ?? TimeProvider.System).GetUtcNow();

        return [.. annotations.Select(annotation => Comment(annotation, now))];
    }

    /// <summary>The store's id behind a comment's, or null for an id this
    /// mapping did not make.</summary>
    public static Guid? AnnotationId(string commentId) =>
        Guid.TryParseExact(commentId, "D", out var id) ? id : null;

    /// <summary>
    /// A reply the read view raised, folded under its remark as the person's — by
    /// <see cref="LocalAuthor"/>, at <paramref name="time"/>'s now (the system clock when
    /// null) — sent as <see cref="ReplyToRemark"/>, which folds it through
    /// <see cref="DevbookRemarkReplies.Append"/>. Answers the remark as stored, or null when
    /// nothing was written: an id this mapping did not make, or one
    /// <see cref="DevbookRemarkReplies.Append"/> refuses.
    /// </summary>
    /// <remarks>Rule: a panel write is the person's, an MCP write the agent's (local ADR 0093 §18).</remarks>
    public static async Task<DevbookAnnotation?> PostReplyAsync(
        Backlog.SharedKernel.Handlers.ICommandHandler<ReplyToRemark.Command, DevbookAnnotation?> send,
        MarkdownCommentReplied reply,
        TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(send);
        ArgumentNullException.ThrowIfNull(reply);

        return AnnotationId(reply.CommentId) is { } id
            ? await send.Handle(new ReplyToRemark.Command(id, LocalAuthor, (time ?? TimeProvider.System).GetUtcNow(), reply.Body)).ConfigureAwait(false)
            : null;
    }

    private static MarkdownComment Comment(DevbookAnnotation annotation, DateTimeOffset now)
    {
        var (note, replies) = DevbookNoteReplies.Split(annotation.Body);

        return new(
            annotation.Id.ToString("D"),
            annotation.BlockIndex,
            note,
            DevbookLocalAuthor.Display(annotation.Author),
            Ago(annotation.CreatedAt, now),
            annotation.Resolved,
            annotation.BlockHash,
            [.. replies.Select(Reply)],
            annotation.Quote);
    }

    /// <summary>One folded reply as the view draws it: the stored ISO value kept
    /// for <c>datetime</c>, read as a local time — or as a date, when that is all
    /// it holds — with the full instant on the title.</summary>
    private static MarkdownCommentReply Reply(DevbookNoteReply reply)
    {
        ArgumentNullException.ThrowIfNull(reply);

        var (when, title) = Readable(reply.At);

        return new MarkdownCommentReply(DevbookLocalAuthor.Display(reply.By), reply.Body, reply.At, when, title);
    }

    /// <summary>An ISO 8601 date or instant as a reader reads it, and its full
    /// form. A date alone stays a date — no time zone moves it. An instant with no
    /// offset is read as UTC, which is what the fold's writers stamp. A value that
    /// does not parse is shown as it was stored rather than dropped.</summary>
    private static (string When, string Title) Readable(string at)
    {
        var value = at.Trim();

        if (!value.Contains('T', StringComparison.Ordinal)
            && DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return (date.ToString("d MMM yyyy", CultureInfo.InvariantCulture), date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture));
        }

        if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var instant))
        {
            var local = instant.ToLocalTime();

            return (local.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture),
                    local.ToString("d MMMM yyyy, HH:mm:ss 'UTC'zzz", CultureInfo.InvariantCulture));
        }

        return (value, value);
    }

    /// <summary>"just now" up to a minute, then minutes, hours and days, then
    /// the date — coarse on purpose, because a remark's age is context rather
    /// than data and a figure that ticked would draw the eye to nothing.</summary>
    internal static string Ago(DateTimeOffset at, DateTimeOffset now)
    {
        var elapsed = now - at;

        if (elapsed < TimeSpan.FromMinutes(1)) return "just now";
        if (elapsed < TimeSpan.FromHours(1)) return Plural((int)elapsed.TotalMinutes, "minute");
        if (elapsed < TimeSpan.FromDays(1)) return Plural((int)elapsed.TotalHours, "hour");
        if (elapsed < TimeSpan.FromDays(30)) return Plural((int)elapsed.TotalDays, "day");

        return at.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    }

    private static string Plural(int count, string unit) =>
        count == 1 ? $"1 {unit} ago" : $"{count} {unit}s ago";
}
