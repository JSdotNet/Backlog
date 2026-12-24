using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>AddPerson</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>AddPersonHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainNoteWrite"/> the Brain's writes share.</summary>
public static class AddPerson
{
    /// <summary>Writes a new person note into the people area (Add person).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(BrainPersonDraft Draft);
}
