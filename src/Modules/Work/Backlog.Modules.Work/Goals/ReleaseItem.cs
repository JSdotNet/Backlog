using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Domain;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>ReleaseItem</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7).</summary>
public sealed class ReleaseItemHandler(ImpedimentChanges changes)
    : ICommandHandler<ReleaseItem.Command, Result<ReleaseItem.Response>>
{
    public async Task<Result<ReleaseItem.Response>> Handle(ReleaseItem.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ImpedimentChanges.ItemOf(command.Item) switch
        {
            Ok<HeldBackItem>(var item) => await changes.ChangeAsync(command.ImpedimentId, impediment => impediment.Release(item), cancellationToken).ConfigureAwait(false) switch
            {
                Ok<ImpedimentDto>(var released) => new ReleaseItem.Response(released),
                Failure failure => failure,
            },
            Failure failure => failure,
        };
    }
}
