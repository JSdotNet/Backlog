using Backlog.UI.Components.Devbook;
using Backlog.UI.Components.Markdown;
using Microsoft.AspNetCore.Components;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The remark controls a chapter panel hands its read view, and the remarks it shows,
/// for a repository that may be archived: an archive withdraws every writing control
/// (local ADR 0029 §4), asked of the archive, not the folder's editability, so a branch
/// snapshot of an active repository keeps taking remarks. One place for both panels.
/// </summary>
/// <remarks>Rule: .devbook/domain/repositories/requirements.md#requirement-remarks-are-not-written-into-an-archived-devbook</remarks>
internal static class DevbookRemarkControls
{
    /// <summary>The six callbacks, or none of them while archived.</summary>
    public static DevbookRemarkCallbacks For(
        object receiver,
        bool repositoryArchived,
        Action<MarkdownCommentStart> add,
        Action<string> resolve,
        Action<MarkdownComment> edit,
        Action<MarkdownCommentReplied> reply,
        Action<string> delete,
        Action removeResolved) =>
        repositoryArchived
            ? default
            : new DevbookRemarkCallbacks(
                EventCallback.Factory.Create(receiver, add),
                EventCallback.Factory.Create(receiver, resolve),
                EventCallback.Factory.Create(receiver, edit),
                EventCallback.Factory.Create(receiver, reply),
                EventCallback.Factory.Create(receiver, delete),
                EventCallback.Factory.Create(receiver, removeResolved));

    /// <summary>The Domain view cards' remarks on <paramref name="files"/> and the five
    /// callbacks a card takes — a remark started on a chapter of one of the files, then as
    /// <see cref="For"/> less Remove resolved — or none of them while archived.</summary>
    public static DomainChapterRemarks ForCards(
        object receiver,
        bool repositoryArchived,
        IReadOnlyList<DomainRemarkedFile> files,
        Action<DomainRemarkStart> add,
        Action<string> resolve,
        Action<MarkdownComment> edit,
        Action<MarkdownCommentReplied> reply,
        Action<string> delete) =>
        repositoryArchived
            ? new DomainChapterRemarks { Files = files }
            : new DomainChapterRemarks
            {
                Files = files,
                OnAdd = EventCallback.Factory.Create(receiver, add),
                OnResolve = EventCallback.Factory.Create(receiver, resolve),
                OnEdit = EventCallback.Factory.Create(receiver, edit),
                OnReply = EventCallback.Factory.Create(receiver, reply),
                OnDelete = EventCallback.Factory.Create(receiver, delete)
            };

    /// <summary>The remarks to show. While archived, a draft nobody typed into
    /// is left out: it was never said, and the read view would open it in an
    /// editor whose save goes nowhere.</summary>
    public static IReadOnlyList<MarkdownComment> Shown(IReadOnlyList<MarkdownComment> comments, bool repositoryArchived) =>
        repositoryArchived
            ? [.. comments.Where(comment => !string.IsNullOrWhiteSpace(comment.Body))]
            : comments;
}

/// <summary>The remark callbacks a read view is bound to; <c>default</c> binds
/// none.</summary>
internal readonly record struct DevbookRemarkCallbacks(
    EventCallback<MarkdownCommentStart> Add,
    EventCallback<string> Resolve,
    EventCallback<MarkdownComment> Edit,
    EventCallback<MarkdownCommentReplied> Reply,
    EventCallback<string> Delete,
    EventCallback RemoveResolved);
