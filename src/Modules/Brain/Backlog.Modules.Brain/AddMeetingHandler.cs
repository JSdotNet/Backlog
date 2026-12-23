using Backlog.Modules.Brain.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Brain;

/// <summary>Handles <see cref="AddMeeting.Command"/>: the write goes to the file through <see cref="IBrainMeetings"/>, at once, since
/// the pane reads what it did (<see cref="BrainNoteFiles.WriteNowAsync"/>). A host that composes no
/// <see cref="IBrainMeetings"/> answers the refusal it would have shown.</summary>
/// <param name="meetings">The Brain's store; null in a host without one.</param>
public sealed class AddMeetingHandler(IBrainMeetings? meetings = null) : ICommandHandler<AddMeeting.Command, BrainNoteWrite>
{
    public Task<BrainNoteWrite> Handle(AddMeeting.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (meetings is null) return Task.FromResult(BrainNoteWrite.Refused(BrainRefusals.NoBrainHere));

        return BrainNoteFiles.WriteNowAsync(nameof(AddMeeting), token => meetings.AddAsync(command.Draft, token), cancellationToken);
    }
}
