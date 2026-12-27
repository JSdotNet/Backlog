using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>The <c>ListPendingNotes</c> use case: its query and its handler, the module's own (local ADR 0085 §6).</summary>
public static class ListPendingNotes
{
    /// <summary>Every live note this desktop changed and has not pushed yet: what the
    /// sync client pushes next (<c>.devbook/architecture/06-runtime-view.md#mobile-note-sync</c>).</summary>
    public sealed record Query;

    /// <summary>
    /// Reads the notes to push: those carrying <see cref="Domain.InboxItem.NotePushPending"/>,
    /// oldest change first. A note taken in from the phone is not among them, so the
    /// desktop never echoes the phone's own copy back. An archived note is not either:
    /// its tombstone leaves through the capture outbox, and a live copy sent beside it
    /// would bring it back.
    /// </summary>
    public sealed class Handler(IInboxReads reads)
        : IQueryHandler<Query, Result<IReadOnlyList<InboxNoteDto>>>
    {
        public async Task<Result<IReadOnlyList<InboxNoteDto>>> Handle(
            Query query,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            return Result.Success(await reads.ListPendingNotesAsync(cancellationToken).ConfigureAwait(false));
        }
    }
}
