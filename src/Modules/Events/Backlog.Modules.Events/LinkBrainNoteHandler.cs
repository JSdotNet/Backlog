using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class LinkBrainNoteHandler(IEventBrainNotes brain, KnowledgeEventEdits edits)
    : ICommandHandler<LinkBrainNote.Command, Result<KnowledgeEventDto>>
{
    public async Task<Result<KnowledgeEventDto>> Handle(LinkBrainNote.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (EventInput.NotePath(command.Path) is not { } normalized) return EventsErrors.NotePathMissing();

        var link = await EventInput.BrainLinkAsync(brain, normalized, command.Title, cancellationToken).ConfigureAwait(false);
        return await edits.ChangeAsync(command.Id, e => e.LinkNote(link), cancellationToken).ConfigureAwait(false);
    }
}
