namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>UnlinkTaskFromIssue</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>UnlinkTaskFromIssueHandler</c> (local ADR 0085 §6, §7).</summary>
public static class UnlinkTaskFromIssue
{
    /// <summary>
    /// Forgets that an entry became something outside this system — the counterpart of
    /// <see cref="LinkTaskToIssue.LinkTaskToIssue.Command"/>. Idempotent: a link the entry does not
    /// hold leaves it as it was and still succeeds.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/work/domain.task.invariants.md#invariant-unlinking-leaves-the-tasks-repositories-as-they-are</remarks>
    public sealed record Command(Guid Id, string RepoId, string ExternalId, string TargetType);

    /// <summary>The task as it stands once the link is forgotten.</summary>
    public sealed record Response(TaskView Entry);
}
