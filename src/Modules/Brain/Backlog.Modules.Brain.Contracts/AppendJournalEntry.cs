using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>AppendJournalEntry</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>AppendJournalEntryHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainJournalAppend"/> the Brain's writes share.</summary>
public static class AppendJournalEntry
{
    /// <summary>Appends a timed line to the day's journal file, creating it from the template when the day has none (local ADR 0092 §15).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(BrainJournalEntry Entry);
}
