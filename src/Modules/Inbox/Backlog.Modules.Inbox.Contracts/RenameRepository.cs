namespace Backlog.Modules.Inbox.Contracts;

/// <summary>The <c>RenameRepository</c> use case's request, published so the screens and the other modules send it to the
/// handler they inject; its handler is the module's <c>RenameRepositoryHandler</c> (local ADR 0085 §6, §7).</summary>
public static class RenameRepository
{
    /// <summary>
    /// Re-points every item assigned to a repository by its former <c>owner/name</c> at the new one, after a rename
    /// on GitHub the registry followed. Registry ids, as <c>AssignRepositories</c> takes them. Only the assignment
    /// moves; the routing record is never edited (.devbook/domain/inbox/domain.invariants.md#invariant-one-routing-target).
    /// Idempotent, and items of every status are covered, archived included, so every chip reads the current name.
    /// </summary>
    public sealed record Command(string OldId, string NewId)
    {
        public static readonly Error BlankId = Error.Validation(
            "inbox.repository.rename_blank_id",
            "Both the old and the new repository id are needed.");
    }

    /// <summary>How many items the rename re-pointed: the number the settings screen's status line says.</summary>
    public sealed record Response(int Changed);
}
