using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>RenameRepository</c> use case, one file (local ADR 0085 §6).</summary>
public static class RenameRepository
{
    /// <summary>
    /// Re-points every entry that names <see cref="OldId"/> at <see cref="NewId"/>,
    /// once the registry has followed a repository rename.
    /// <para>
    /// Without it the next <c>ReconcileRepositoryIds</c> pass would register <see cref="OldId"/>
    /// as a directory-less repository. Idempotent; tombstoned entries are left alone.
    /// </para>
    /// </summary>
    /// <remarks>Rule: .devbook/domain/repositories/requirements.md#requirement-a-rename-re-points-what-was-filed-against-the-old-name (local ADR 0102)</remarks>
    public sealed record Command(string OldId, string NewId)
    {
        public static readonly Error BlankId = Error.Validation(
            "repository.rename_blank_id",
            "Both the old and the new repository id are needed.");
    }

    /// <summary>Runs the rewrite and answers how many entries it changed, for the
    /// same reason the reconcile pass does: the caller is a settings screen with a
    /// status line, and the count is what it has to say.</summary>
    public sealed class Handler(ITaskRepository entries)
        : ICommandHandler<Command, Result<int>>
    {
        public async Task<Result<int>> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);

            if (string.IsNullOrWhiteSpace(command.OldId) || string.IsNullOrWhiteSpace(command.NewId))
            {
                return Command.BlankId;
            }

            if (string.Equals(command.OldId.Trim(), command.NewId.Trim(), StringComparison.OrdinalIgnoreCase)) return 0;

            // Snapshotted before the loop saves into the store it read from, as the
            // reconcile pass does.
            var stored = (await entries.ListAsync(cancellationToken).ConfigureAwait(false)).ToList();
            var changed = 0;

            foreach (var entry in stored)
            {
                if (!entry.RenameRepository(command.OldId.Trim(), command.NewId.Trim())) continue;

                await entries.SaveAsync(entry, cancellationToken).ConfigureAwait(false);
                changed++;
            }

            return changed;
        }
    }
}
