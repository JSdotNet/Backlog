using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>HoldBackItem</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7).</summary>
public sealed class HoldBackItemHandler(ImpedimentChanges changes)
    : ICommandHandler<HoldBackItem.Command, Result<HoldBackItem.Response>>
{
    public async Task<Result<HoldBackItem.Response>> Handle(HoldBackItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ImpedimentChanges.ItemOf(command.Item) switch
        {
            Ok<HeldBackItem>(var item) => await changes.ChangeAsync(command.ImpedimentId, impediment => impediment.HoldBack(item), cancellationToken).ConfigureAwait(false) switch
            {
                Ok<ImpedimentDto>(var linked) => new HoldBackItem.Response(linked),
                Failure failure => failure,
            },
            Failure failure => failure,
        };
    }
}
