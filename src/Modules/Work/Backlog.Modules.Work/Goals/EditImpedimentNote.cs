using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>EditImpedimentNote</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7).</summary>
public sealed class EditImpedimentNoteHandler(ImpedimentChanges changes)
    : ICommandHandler<EditImpedimentNote.Command, Result<EditImpedimentNote.Response>>
{
    public async Task<Result<EditImpedimentNote.Response>> Handle(EditImpedimentNote.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await changes.ChangeAsync(command.ImpedimentId, impediment => impediment.EditNote(command.Note), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<ImpedimentDto>(var edited) => new EditImpedimentNote.Response(edited),
            Failure failure => failure,
        };
    }
}
