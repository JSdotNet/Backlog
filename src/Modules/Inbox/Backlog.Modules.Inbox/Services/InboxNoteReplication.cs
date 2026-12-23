using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Services;

/// <summary>
/// The published <see cref="IInboxNoteReplication"/> port over the slices behind
/// it. None of the handlers fails, so the <see cref="Result"/> is unwrapped here
/// and the caller sees the value alone, as <see cref="InboxIntake"/> does.
/// </summary>
internal sealed class InboxNoteReplication(
    ICommandHandler<ReceiveNote.Command, Result<InboxIntakeOutcome>> receive,
    IQueryHandler<ListPendingNotes.Query, Result<IReadOnlyList<InboxNoteDto>>> pending,
    ICommandHandler<MarkNotesPushed.Command, Result> pushed)
    : IInboxNoteReplication
{
    public async Task<InboxIntakeOutcome> ReceiveAsync(InboxNoteDto note, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(note);

        var result = await receive.Handle(new ReceiveNote.Command(note), cancellationToken).ConfigureAwait(false);

        return result switch
        {
            Ok<InboxIntakeOutcome>(var outcome) => outcome,
            Failure => throw new InvalidOperationException("A failed result has no value."),
        };
    }

    public async Task<IReadOnlyList<InboxNoteDto>> ListPendingAsync(CancellationToken cancellationToken = default)
    {
        var result = await pending.Handle(new ListPendingNotes.Query(), cancellationToken).ConfigureAwait(false);

        return result switch
        {
            Ok<IReadOnlyList<InboxNoteDto>>(var notes) => notes,
            Failure => throw new InvalidOperationException("A failed result has no value."),
        };
    }

    public Task MarkPushedAsync(IReadOnlyList<InboxNoteDto> notes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notes);

        return pushed.Handle(new MarkNotesPushed.Command(notes), cancellationToken);
    }
}
