using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>WriteNote</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>WriteNoteHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainNoteWrite"/> the Brain's writes share.</summary>
public static class WriteNote
{
    /// <summary>Writes a new note into the Brain — the inbox area, or the folder the draft names — as the pane's Capture, triage's To Brain and a harvested Talk note do; never overwrites.</summary>
    /// <param name="Draft">The note.</param>
    /// <param name="Retried">A write the folder refuses is tried again, and the last try's <see cref="IOException"/>,
    /// whose message is for the person, reaches the sender; false answers the first failure in words.</param>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(BrainNoteDraft Draft, bool Retried = false);
}
