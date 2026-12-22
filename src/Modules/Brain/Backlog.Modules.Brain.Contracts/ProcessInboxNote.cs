using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>ProcessInboxNote</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>ProcessInboxNoteHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainInboxMove"/> the Brain's writes share.</summary>
public static class ProcessInboxNote
{
    /// <summary>Sets a note of the Brain's inbox aside as processed, moving it to the processed archive (local ADR 0092 §14).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(string NotePath);
}
