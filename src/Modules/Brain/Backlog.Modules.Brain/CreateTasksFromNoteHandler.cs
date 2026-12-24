using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Handles <see cref="CreateTasksFromNote.Command"/>: the write goes to the file through <see cref="IBrainPickup"/>, at once, since
/// the pane reads what it did (<see cref="BrainNoteFiles.WriteNowAsync"/>). A host that composes no
/// <see cref="IBrainPickup"/> answers the refusal it would have shown.</summary>
/// <param name="pickup">The Brain's store; null in a host without one.</param>
public sealed class CreateTasksFromNoteHandler(IBrainPickup? pickup = null) : ICommandHandler<CreateTasksFromNote.Command, BrainPickupResult>
{
    public Task<BrainPickupResult> Handle(CreateTasksFromNote.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (pickup is null) return Task.FromResult(BrainPickupResult.Failed(BrainRefusals.NoBacklogHere));

        return BrainNoteFiles.WriteNowAsync(nameof(CreateTasksFromNote), token => pickup.CreateTasksAsync(command.NotePath, command.Lines, command.Life, token), cancellationToken);
    }
}
