using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class RelinkBrainNoteHandler(IEventBrainNotes brain, KnowledgeEventEdits edits)
    : ICommandHandler<RelinkBrainNote.Command, Result<KnowledgeEventDto>>
{
    public async Task<Result<KnowledgeEventDto>> Handle(RelinkBrainNote.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (EventInput.NotePath(command.OldPath) is not { } from || EventInput.NotePath(command.NewPath) is not { } to)
            return EventsErrors.NotePathMissing();

        var replacement = await EventInput.BrainLinkAsync(brain, to, command.Title, cancellationToken).ConfigureAwait(false);
        return await edits.ChangeAsync(command.Id, e => e.ReplaceNoteLink(NoteLink.Create(NoteLinkKind.Brain, from, null), replacement), cancellationToken)
            .ConfigureAwait(false);
    }
}
