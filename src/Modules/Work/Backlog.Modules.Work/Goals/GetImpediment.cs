using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>The handler of the <c>GetImpediment</c> use case, whose request
/// <c>Backlog.Modules.Work.Contracts</c> publishes (local ADR 0085 §6, §7). It projects one
/// impediment through the read port and loads none.</summary>
public sealed class GetImpedimentHandler(IImpedimentReads reads)
    : IQueryHandler<GetImpediment.Query, Result<ImpedimentDto>>
{
    public async Task<Result<ImpedimentDto>> Handle(GetImpediment.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return await reads.GetAsync(query.ImpedimentId, cancellationToken).ConfigureAwait(false) is { } impediment
            ? impediment
            : GoalsErrors.ImpedimentNotFound(query.ImpedimentId);
    }
}
