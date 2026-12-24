using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>CreateTasksFromNote</c> use case's request, published so the pane and the other modules send it to the
/// handler they inject; its handler is the module's <c>CreateTasksFromNoteHandler</c> (local ADR 0085 §6, §7). It answers
/// the <see cref="BrainPickupResult"/> the Brain's writes share.</summary>
public static class CreateTasksFromNote
{
    /// <summary>Makes each of <paramref name="Lines"/> of the note at <paramref name="NotePath"/> a task with the note's <paramref name="Life"/>, and writes their links back into the note (the inbox queue's Make tasks).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(string NotePath, IReadOnlyList<string> Lines, string? Life);
}
