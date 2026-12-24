using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Domain;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox;

/// <summary>The <c>MarkNotesPushed</c> use case: its command and its handler, the module's own (local ADR 0085 §6).</summary>
public static class MarkNotesPushed
{
    /// <summary>The replica took these notes, each as it was at its
    /// <see cref="InboxNoteDto.UpdatedAt"/>.</summary>
    public sealed record Command(IReadOnlyList<InboxNoteDto> Pushed);

    /// <summary>
    /// Clears the push flag on each note the replica took, unless the note changed
    /// again while the push was in flight: that later edit still goes out next time.
    /// A note gone since (deleted) is skipped; its tombstone is the acknowledgement's.
    /// </summary>
    public sealed class Handler(IInboxItemRepository items)
        : ICommandHandler<Command, Result>
    {
        public async Task<Result> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            foreach (var note in command.Pushed)
            {
                if (await items.GetAsync(note.Id, cancellationToken).ConfigureAwait(false) is not { NotePushPending: true } item)
                {
                    continue;
                }

                item.MarkNotePushed(note.UpdatedAt);
                if (!item.NotePushPending) await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);
            }

            return Result.Success();
        }
    }
}
