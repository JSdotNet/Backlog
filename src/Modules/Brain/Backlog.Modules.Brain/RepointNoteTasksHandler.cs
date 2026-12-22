using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Handles <see cref="RepointNoteTasks.Command"/> through <see cref="IBrainPickup"/>, at once
/// (<see cref="BrainNoteFiles.WriteNowAsync"/>). A host without the pickup repoints nothing.</summary>
/// <param name="pickup">The pickup; null in a host without a backlog.</param>
public sealed class RepointNoteTasksHandler(IBrainPickup? pickup = null) : ICommandHandler<RepointNoteTasks.Command, RepointNoteTasks.Response>
{
    public async Task<RepointNoteTasks.Response> Handle(RepointNoteTasks.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (pickup is null) return new RepointNoteTasks.Response(0);

        var repointed = await BrainNoteFiles.WriteNowAsync(
            nameof(RepointNoteTasks),
            token => pickup.RepointTasksAsync(command.TaskIds, command.FromPath, command.ToPath, token),
            cancellationToken).ConfigureAwait(false);
        return new RepointNoteTasks.Response(repointed);
    }
}
