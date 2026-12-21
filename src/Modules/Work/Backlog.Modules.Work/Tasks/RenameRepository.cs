using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of <c>RenameRepository</c>, whose request and response <c>Work.Contracts</c> publishes (local ADR 0085 §6, §7). Runs the rewrite and answers how many entries it changed, for the
/// same reason the reconcile pass does: the caller is a settings screen with a
/// status line, and the count is what it has to say.</summary>
public sealed class RenameRepositoryHandler(ITaskRepository entries)
    : ICommandHandler<RenameRepository.Command, Result<RenameRepository.Response>>
{
    public Task<Result<RenameRepository.Response>> Handle(RenameRepository.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result<RenameRepository.Response>> HandleCore(RenameRepository.Command command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.OldId) || string.IsNullOrWhiteSpace(command.NewId))
        {
            return RenameRepository.Command.BlankId;
        }

        if (string.Equals(command.OldId.Trim(), command.NewId.Trim(), StringComparison.OrdinalIgnoreCase)) return new RenameRepository.Response(0);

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

        return new RenameRepository.Response(changed);
    }
}
