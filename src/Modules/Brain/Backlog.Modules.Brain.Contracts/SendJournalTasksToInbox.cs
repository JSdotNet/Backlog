using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>SendJournalTasksToInbox</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>SendJournalTasksToInboxHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainJournalSend"/> the Brain's writes share.</summary>
public static class SendJournalTasksToInbox
{
    /// <summary>Sends each journal task line up to <paramref name="Through"/> that is not sent yet to the Inbox, marking it sent (local ADR 0092 §15).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(DateOnly Through);
}
