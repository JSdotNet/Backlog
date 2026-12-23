using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>MoveImpediment</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). The impediment takes
/// the command as its move (<see cref="IMoveImpedimentSpec"/>), on the host's today in local time.</summary>
public sealed class MoveImpedimentHandler(ImpedimentChanges changes, TimeProvider clock)
    : ICommandHandler<MoveImpediment.Command, Result<MoveImpediment.Response>>
{
    public async Task<Result<MoveImpediment.Response>> Handle(MoveImpediment.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        return await changes.ChangeAsync(command.ImpedimentId, impediment => impediment.MoveTo(command, today), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<ImpedimentDto>(var moved) => new MoveImpediment.Response(moved),
            Failure failure => failure,
        };
    }
}
