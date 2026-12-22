using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Domain;
using Backlog.Modules.Events.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Events;

public sealed class UnlinkEventNoteHandler(KnowledgeEventEdits edits)
    : ICommandHandler<UnlinkEventNote.Command, Result<KnowledgeEventDto>>
{
    public Task<Result<KnowledgeEventDto>> Handle(UnlinkEventNote.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var named = command.Kind == NoteLinkKind.Brain ? EventInput.NotePath(command.Reference) : command.Reference?.Trim();
        if (string.IsNullOrEmpty(named)) return Task.FromResult<Result<KnowledgeEventDto>>(EventsErrors.NotePathMissing());

        return edits.ChangeAsync(command.Id, e => e.UnlinkNote(NoteLink.Create(command.Kind, named, null)), cancellationToken);
    }
}
