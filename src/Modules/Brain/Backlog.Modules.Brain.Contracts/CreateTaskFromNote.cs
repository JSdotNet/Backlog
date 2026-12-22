using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>CreateTaskFromNote</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>CreateTaskFromNoteHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainPickupResult"/> the Brain's writes share.</summary>
public static class CreateTaskFromNote
{
    /// <summary>Makes the note at <paramref name="NotePath"/>, or its <paramref name="Line"/>, a task in the backlog and writes the task's link back into the note (Create task).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(string NotePath, string? Line = null);
}
