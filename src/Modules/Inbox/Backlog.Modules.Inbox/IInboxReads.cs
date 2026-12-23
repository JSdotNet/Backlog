using Backlog.Modules.Inbox.Contracts.DataTransferObjects;

namespace Backlog.Modules.Inbox;

/// <summary>
/// The read side of the Inbox, beside <see cref="IInboxItemRepository"/> and
/// <see cref="IInboxOrganizerRepository"/>: each member answers the shape a query hands back, so
/// the snapshot, the pending notes and an attachment's file are read without a query handler
/// touching the repositories. It writes nothing and tracks nothing (local ADR 0085 §6).
/// </summary>
/// <remarks>
/// <see cref="Services.InboxReads"/> answers it over the two repositories, and
/// <c>InboxReadsTests</c> holds each member to what the repository reads from the same store.
/// Decision: local ADR 0085 §6, §13; app-defaults ADR 0005 (read side).
/// </remarks>
public interface IInboxReads
{
    /// <summary>Every item but a journal, as the snapshot lists it.</summary>
    Task<IReadOnlyList<InboxItemDto>> ListItemsAsync(CancellationToken cancellationToken = default);

    /// <summary>Every list, in the person's order.</summary>
    Task<IReadOnlyList<InboxListDto>> ListListsAsync(CancellationToken cancellationToken = default);

    /// <summary>Every group, in the person's order.</summary>
    Task<IReadOnlyList<InboxGroupDto>> ListGroupsAsync(CancellationToken cancellationToken = default);

    /// <summary>Every live note this desktop changed and has not pushed yet, oldest change first.</summary>
    Task<IReadOnlyList<InboxNoteDto>> ListPendingNotesAsync(CancellationToken cancellationToken = default);

    /// <summary>Where on this machine the file <paramref name="attachmentId"/> of item
    /// <paramref name="itemId"/> is, or the refusal: no such item, no such file, or a file not
    /// downloaded.</summary>
    Task<Result<string>> DownloadedAttachmentPathAsync(Guid itemId, Guid attachmentId, CancellationToken cancellationToken = default);
}
