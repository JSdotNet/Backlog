using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Handles <see cref="AddPerson.Command"/>: the write goes to the file through <see cref="IBrainPeople"/>, at once, since
/// the pane reads what it did (<see cref="BrainNoteFiles.WriteNowAsync"/>). A host that composes no
/// <see cref="IBrainPeople"/> answers the refusal it would have shown.</summary>
/// <param name="people">The Brain's store; null in a host without one.</param>
public sealed class AddPersonHandler(IBrainPeople? people = null) : ICommandHandler<AddPerson.Command, BrainNoteWrite>
{
    public Task<BrainNoteWrite> Handle(AddPerson.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (people is null) return Task.FromResult(BrainNoteWrite.Refused(BrainRefusals.NoBrainHere));

        return BrainNoteFiles.WriteNowAsync(nameof(AddPerson), token => people.AddAsync(command.Draft, token), cancellationToken);
    }
}
