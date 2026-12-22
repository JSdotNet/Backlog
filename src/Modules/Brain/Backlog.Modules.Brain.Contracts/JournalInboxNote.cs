using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>JournalInboxNote</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>JournalInboxNoteHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainInboxMove"/> the Brain's writes share.</summary>
public static class JournalInboxNote
{
    /// <summary>Adds a note of the Brain's inbox to today's journal, and moves the stamped original to the processed archive (local ADR 0092 §14).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(string NotePath);
}
