using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>ListImpediments</c> use case, whose request
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). It projects the
/// impediments through the read port; what the stand-up shows of them — the open ones, and those
/// resolved in the last window — is the list's filter.</summary>
public sealed class ListImpedimentsHandler(IImpedimentReads reads)
    : IQueryHandler<ListImpediments.Query, IReadOnlyList<ImpedimentDto>>
{
    public async Task<IReadOnlyList<ImpedimentDto>> Handle(ListImpediments.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var all = await reads.ListAsync(cancellationToken).ConfigureAwait(false);

        return
        [
            .. all.Where(impediment => impediment.IsOpen
                || (query.ResolvedFrom is { } from
                    && query.ResolvedTo is { } to
                    && impediment.ResolvedOn is { } resolved
                    && resolved >= from
                    && resolved <= to))
        ];
    }
}
