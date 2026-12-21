using Backlog.Modules.Work.Contracts.Goals;
using Backlog.Modules.Work.Contracts.Goals.DataTransferObjects;
using Backlog.Modules.Work.Goals.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Goals;

/// <summary>
/// The handler of the <c>ReadStandUp</c> use case, whose request <c>Backlog.Modules.Work.Contracts</c>
/// publishes (local ADR 0085 §6, §7): the goals and the impediments projected through their read
/// ports, read with Tasks and the pull requests by <see cref="StandUpReader"/>. A query that names no
/// day reads the host's today in local time, and one that names no length reads the person's own.
/// </summary>
public sealed class ReadStandUpHandler(IGoalReads goals, IImpedimentReads impediments, StandUpReader reader)
    : IQueryHandler<ReadStandUp.Query, StandUpDto>
{
    public async Task<StandUpDto> Handle(ReadStandUp.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var all = await goals.ListAsync(cancellationToken).ConfigureAwait(false);
        var raised = await impediments.ListAsync(cancellationToken).ConfigureAwait(false);

        return await reader.ReadAsync(all, raised, query.Today, query.Length, cancellationToken).ConfigureAwait(false);
    }
}
