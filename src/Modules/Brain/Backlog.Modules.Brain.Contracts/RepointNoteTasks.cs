using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain.Contracts;

/// <summary>The <c>RepointNoteTasks</c> use case's request and answer, published so the pane sends it to the
/// handler it injects; its handler is the module's <c>RepointNoteTasksHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RepointNoteTasks
{
    /// <summary>Points the tasks <paramref name="TaskIds"/> that name the note at <paramref name="FromPath"/>
    /// at <paramref name="ToPath"/> instead, where the note moved to (the inbox queue's File and Journal).</summary>
    [OutsideUnitOfWork(BrainUseCases.AFileNoTransactionHolds)]
    public sealed record Command(IReadOnlyList<string> TaskIds, string FromPath, string ToPath);

    /// <summary>How many tasks now point at the note's new path.</summary>
    public sealed record Response(int Repointed);
}
