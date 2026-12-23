using Backlog.Modules.Devbook.Abstractions;
using Backlog.UI.Components.Markdown;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The remark writes the Domain view's As written reading and its unit pages' cards
/// share, so a remark left on a card and one left beside its heading are the same
/// remark: one store, keyed by the repository, the file as <c>.domain/&lt;path&gt;</c> in
/// its own case, and the branch the folder was read from.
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
    public static void Add(
        IDevbookAnnotationStore store, string? repositoryAlias, string documentPath, string? branch, MarkdownCommentStart start, string? digest) =>
        store.Add(repositoryAlias, documentPath, start.BlockIndex, DevbookAnnotationComments.LocalAuthor, digest, branch: branch, quote: start.Quote);

    /// <summary>A remark resolved, or reopened when it was resolved.</summary>
    public static void Resolve(IDevbookAnnotationStore store, string commentId)
    {
        if (DevbookAnnotationComments.AnnotationId(commentId) is not { } id || store.Find(id) is not { } annotation) return;

        store.SetResolved(id, !annotation.Resolved);
    }

    /// <summary>The note's own text replaced, its replies re-folded below it.</summary>
    public static void Edit(IDevbookAnnotationStore store, MarkdownComment edited)
    {
        if (DevbookAnnotationComments.AnnotationId(edited.Id) is not { } id || store.Find(id) is not { } annotation) return;

        store.Edit(id, DevbookNoteReplies.WithNote(annotation.Body, edited.Body));
    }

    /// <summary>The person's reply folded under the remark it answers, at
    /// <paramref name="time"/>'s now (the system clock when null).</summary>
    public static void Reply(IDevbookAnnotationStore store, MarkdownCommentReplied reply, TimeProvider? time) =>
        DevbookAnnotationComments.PostReply(store, reply, time);

    /// <summary>A remark taken away: a draft outright, anything else as a tombstone.</summary>
    public static void Delete(IDevbookAnnotationStore store, string commentId)
    {
        if (DevbookAnnotationComments.AnnotationId(commentId) is { } id) store.Delete(id);
    }
}
