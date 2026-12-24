namespace Backlog.Modules.Work.Contracts.Tasks;

/// <summary>The <c>RefileRepositoryTasks</c> use case's request and response, published so the screens and the other modules
/// send it to the <c>ICommandHandler</c> they inject; its handler is the module's
/// <c>RefileRepositoryTasksHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RefileRepositoryTasks
{
    /// <summary>Moves the open (Draft, Ready, In progress) tasks of a repository being archived to
    /// <see cref="MoveToId"/>, replacing only that repository in their filing, or drops them to
    /// <c>archived</c> with their filing kept. Idempotent; soft-deleted entries are left alone.</summary>
    /// <remarks>Not <c>TaskItem.RenameRepository</c>: an issue link still points where the issue lives.
    /// Drop sets the status outside the lifecycle graph, as a person's <c>!archived</c> edit does.
    /// Rule: .devbook/domain/repositories/requirements.md#requirement-archiving-offers-to-move-or-drop-the-open-tasks</remarks>
    /// <param name="RepositoryId">The <c>owner/name</c> of the repository being archived, matched without regard to case.</param>
    /// <param name="MoveToId">The <c>owner/name</c> the open tasks move to; null when they are dropped.</param>
    /// <param name="Drop">Whether the open tasks are dropped rather than moved.</param>
    public sealed record Command(string RepositoryId, string? MoveToId, bool Drop)
    {
        /// <summary>The request is not exactly one move to another repository or one
        /// drop.</summary>
        public static readonly Error Invalid = Error.Validation(
            "repository.refile_invalid",
            "Name the repository and either the repository to move its open tasks to, or drop them.");
    }

    /// <summary>How many tasks were moved or dropped: the count a settings screen's status line or a startup log
    /// says, and how a test tells "nothing to do" from "did not run".</summary>
    public sealed record Response(int Changed);
}
