using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>SetBookNote</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>SetBookNoteHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainBookWrite"/> the Brain's writes share.</summary>
public static class SetBookNote
{
    /// <summary>Writes the person's note on the book at <paramref name="Path"/>, or clears it when <paramref name="Note"/> is blank.</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(string Path, string? Note);
}
