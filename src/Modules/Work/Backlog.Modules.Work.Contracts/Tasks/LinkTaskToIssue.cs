namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>LinkTaskToIssue</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>LinkTaskToIssueHandler</c> (local ADR 0085 §6, §7).</summary>
public static class LinkTaskToIssue
{
    /// <summary>
    /// Records on the entry that it was projected to something outside this system, such
    /// as a GitHub issue, and files it under that repository too. The host does the
    /// projecting and reports back what it created.
    /// </summary>
    /// <remarks>Term: .devbook/domain/work/domain.task.md#projection-ref</remarks>
    /// <param name="ExpectedUpdatedAt">The version the caller read the entry at, or
    /// null to link on whatever the store holds.</param>
    public sealed record Command(
        Guid Id,
        string RepoId,
        string ExternalId,
        string TargetType,
        DateTimeOffset? ExpectedUpdatedAt = null);

    /// <summary>The task as it stands once the link is recorded.</summary>
    public sealed record Response(TaskView Entry);
}
