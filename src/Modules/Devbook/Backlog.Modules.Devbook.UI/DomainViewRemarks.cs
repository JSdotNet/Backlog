using Backlog.Modules.Devbook.Contracts;
using Backlog.UI.Components.Markdown;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The remark writes the Domain view's As written reading and its unit pages' cards
/// share, so a remark left on a card and one left beside its heading are the same
/// remark: one store, keyed by the repository, the file as <c>.domain/&lt;path&gt;</c> in
/// its own case, and the branch the folder was read from. Each write is sent as its use
/// case through <see cref="DevbookWrites"/>; the store is only read.
/// </summary>
/// <remarks>Rule: .devbook/domain/devbook/requirements.md#requirement-a-card-carries-the-remarks-of-its-chapter</remarks>
internal static class DomainViewRemarks
{
    /// <summary>The remarks shown on one file: drafts left out while the repository
    /// is archived (<see cref="DevbookRemarkControls.Shown"/>).</summary>
    /// <param name="branch">The branch the folder was read from; null for the default.</param>
    public static IReadOnlyList<MarkdownComment> On(
        IDevbookAnnotationStore store, string? repositoryAlias, string documentPath, string? branch, bool repositoryArchived) =>
        DevbookRemarkControls.Shown(DevbookAnnotationComments.Comments(store.List(repositoryAlias, documentPath, branch)), repositoryArchived);

    /// <summary>An empty remark against the block at <paramref name="start"/>'s index,
    /// anchored by <paramref name="digest"/> (<see cref="MdBlockDigest"/>, null for an
    /// index-only anchor): the read view opens it straight into its textarea.</summary>
    public static Task AddAsync(
        DevbookWrites writes, string? repositoryAlias, string documentPath, string? branch, MarkdownCommentStart start, string? digest) =>
        writes.AddRemark.Handle(new AddRemark.Command(
            repositoryAlias, documentPath, start.BlockIndex, DevbookAnnotationComments.LocalAuthor, digest, Branch: branch, Quote: start.Quote));

    /// <summary>A remark resolved, or reopened when it was resolved.</summary>
    public static async Task ResolveAsync(DevbookWrites writes, IDevbookAnnotationStore store, string commentId)
    {
        if (DevbookAnnotationComments.AnnotationId(commentId) is not { } id || store.Find(id) is not { } annotation) return;

        await writes.SetRemarkResolved.Handle(new SetRemarkResolved.Command(id, !annotation.Resolved)).ConfigureAwait(false);
    }

    /// <summary>The note's own text replaced, its replies re-folded below it.</summary>
    public static async Task EditAsync(DevbookWrites writes, IDevbookAnnotationStore store, MarkdownComment edited)
    {
        if (DevbookAnnotationComments.AnnotationId(edited.Id) is not { } id || store.Find(id) is not { } annotation) return;

        await writes.EditRemark.Handle(new EditRemark.Command(id, DevbookNoteReplies.WithNote(annotation.Body, edited.Body))).ConfigureAwait(false);
    }

    /// <summary>The person's reply folded under the remark it answers, at
    /// <paramref name="time"/>'s now (the system clock when null).</summary>
    public static Task ReplyAsync(DevbookWrites writes, MarkdownCommentReplied reply, TimeProvider? time) =>
        DevbookAnnotationComments.PostReplyAsync(writes.ReplyToRemark, reply, time);

    /// <summary>A remark taken away: a draft outright, anything else as a tombstone.</summary>
    public static async Task DeleteAsync(DevbookWrites writes, string commentId)
    {
        if (DevbookAnnotationComments.AnnotationId(commentId) is not { } id) return;

        await writes.DeleteRemark.Handle(new DeleteRemark.Command(id)).ConfigureAwait(false);
    }
}
