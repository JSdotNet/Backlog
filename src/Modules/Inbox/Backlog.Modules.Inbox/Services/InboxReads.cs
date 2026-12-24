using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Domain;

namespace Backlog.Modules.Inbox.Services;

/// <summary>
/// The one <see cref="IInboxReads"/>: the store's rows, read through the two repositories and
/// projected into the shapes the queries answer. A query handler takes this port, never the
/// repositories (local ADR 0085 §6).
/// </summary>
public sealed class InboxReads(IInboxItemRepository items, IInboxOrganizerRepository organizer) : IInboxReads
{
    public async Task<IReadOnlyList<InboxItemDto>> ListItemsAsync(CancellationToken cancellationToken = default)
    {
        var all = await items.ListAsync(cancellationToken).ConfigureAwait(false);

        // A journal item is never triaged and never shows in the queue, its lines
        // reaching the Brain's day file instead (local ADR 0092 §15).
        return [.. all.Where(item => !item.IsJournal).Select(item => item.ToDto())];
    }

    public async Task<IReadOnlyList<InboxListDto>> ListListsAsync(CancellationToken cancellationToken = default) =>
        [.. (await organizer.ListListsAsync(cancellationToken).ConfigureAwait(false)).Select(list => list.ToDto())];

    public async Task<IReadOnlyList<InboxGroupDto>> ListGroupsAsync(CancellationToken cancellationToken = default) =>
        [.. (await organizer.ListGroupsAsync(cancellationToken).ConfigureAwait(false)).Select(group => group.ToDto())];

    public async Task<IReadOnlyList<InboxNoteDto>> ListPendingNotesAsync(CancellationToken cancellationToken = default)
    {
        var all = await items.ListAsync(cancellationToken).ConfigureAwait(false);

        return
        [
            .. all
                .Where(item => item.IsNote && item.NotePushPending && item.Status is not InboxStatus.Archived)
                .OrderBy(item => item.EditedAt)
                .Select(ToNote),
        ];
    }

    public async Task<Result<string>> DownloadedAttachmentPathAsync(Guid itemId, Guid attachmentId, CancellationToken cancellationToken = default)
    {
        var found = await DownloadedAttachment.FindAsync(items, itemId, attachmentId, cancellationToken).ConfigureAwait(false);
        return found switch
        {
            Ok<InboxAttachment>(var attachment) => attachment.LocalPath!,
            Failure failure => failure,
        };
    }

    /// <summary>The note as it crosses the replica: its text, its files as
    /// metadata, its own stamp and nothing the desktop decided about it.</summary>
    internal static InboxNoteDto ToNote(InboxItem item) => new(
        item.Id,
        item.Title,
        string.IsNullOrEmpty(item.BodyMd) ? null : item.BodyMd,
        item.Source.Channel,
        item.CapturedAt,
        item.EditedAt,
        DeletedAt: null,
        Tags: [.. item.Tags.Select(tag => tag.Name)],
        Attachments: item.Attachments.Count == 0
            ? null
            : [.. item.Attachments.Select(file => new InboxCaptureAttachmentDto(
                file.Id, file.Name, file.ContentType, file.SizeBytes, file.Sha256))],
        Kind: item.KindSlug);
}
