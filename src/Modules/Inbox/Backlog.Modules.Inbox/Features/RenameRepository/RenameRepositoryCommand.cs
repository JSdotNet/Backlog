using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Features.RenameRepository;

/// <summary>
/// Re-points every item assigned to a repository by its former <c>owner/name</c> at the new one, after a rename
/// on GitHub the registry followed. Registry ids, as <c>AssignRepositories</c> takes them. Only the assignment
/// moves; the routing record is never edited (.devbook/domain/inbox/domain.invariants.md#invariant-one-routing-target).
/// Idempotent, and items of every status are covered, archived included, so every chip reads the current name.
/// </summary>
public sealed record RenameRepositoryCommand(string OldId, string NewId)
{
    public static readonly Error BlankId = Error.Validation(
        "inbox.repository.rename_blank_id",
        "Both the old and the new repository id are needed.");
}

/// <summary>Runs the rewrite and answers how many items it changed, so the
/// settings screen that asked has a number for its status line.</summary>
public sealed class RenameRepositoryCommandHandler(IInboxItemRepository items)
    : ICommandHandler<RenameRepositoryCommand, Result<int>>
{
    public async Task<Result<int>> Handle(RenameRepositoryCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.OldId) || string.IsNullOrWhiteSpace(command.NewId))
        {
            return RenameRepositoryCommand.BlankId;
        }

        if (string.Equals(command.OldId.Trim(), command.NewId.Trim(), StringComparison.OrdinalIgnoreCase)) return 0;

        // Snapshotted before the loop saves into the store it read from.
        var stored = (await items.ListAsync(cancellationToken).ConfigureAwait(false)).ToList();
        var changed = 0;

        foreach (var item in stored)
        {
            if (!item.RenameRepository(command.OldId.Trim(), command.NewId.Trim())) continue;

            await items.SaveAsync(item, cancellationToken).ConfigureAwait(false);
            changed++;
        }

        return changed;
    }
}
