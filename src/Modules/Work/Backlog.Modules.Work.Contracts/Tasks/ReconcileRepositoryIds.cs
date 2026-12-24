namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>ReconcileRepositoryIds</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>ReconcileRepositoryIdsHandler</c> (local ADR 0085 §6, §7).</summary>
public static class ReconcileRepositoryIds
{
    /// <summary>
    /// Brings every entry's <c>repo_ids</c> up to the identity the registry states, at startup
    /// and after the workspace root moves; an entry naming a renamed coordinate follows the rename.
    /// <para>
    /// Rewrites through <c>TaskItem.RenameRepository</c> so issue links move with the assignment.
    /// Idempotent, so it needs no version column (local ADR 0086 §4); the metadata line is composed
    /// from these fields, so no markdown is rewritten.
    /// </para>
    /// </summary>
    /// <remarks>Rule: .devbook/domain/repositories/domain.md#rename-record</remarks>
    public sealed record Command();

    /// <summary>How many tasks the pass changed: the count a settings screen's status line or a startup log
    /// says, and how a test tells "nothing to do" from "did not run".</summary>
    public sealed record Response(int Changed);
}
