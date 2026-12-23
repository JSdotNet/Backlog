using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>SetCheckAgain</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7).</summary>
public sealed class SetCheckAgainHandler(ImpedimentChanges changes)
    : ICommandHandler<SetCheckAgain.Command, Result<SetCheckAgain.Response>>
{
    public async Task<Result<SetCheckAgain.Response>> Handle(SetCheckAgain.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await changes.ChangeAsync(command.ImpedimentId, impediment => impediment.SetCheckAgain(command.CheckAgain), cancellationToken).ConfigureAwait(false) switch
        {
            Ok<ImpedimentDto>(var set) => new SetCheckAgain.Response(set),
            Failure failure => failure,
        };
    }
}
