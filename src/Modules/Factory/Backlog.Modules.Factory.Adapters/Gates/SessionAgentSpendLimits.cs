using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Sessions.Abstractions;

namespace Backlog.Modules.Factory.Adapters.Gates;

/// <summary>
/// The spend a project manager's approval is checked against (local ADR 0094 §17 and §18), read
/// through the Sessions context's published limits: the day's budget spent, and the run's entry's
/// per-item cap spent. A host that composed no limits reads as unknown, and a read that fails is
/// the sequencer's to read as unknown: neither lets an approval through.
/// </summary>
/// <param name="limits">Backlog's limits; null where the host composed none.</param>
public sealed class SessionAgentSpendLimits(Func<IAgentLimitsReader?> limits) : IAgentSpendLimits
{
    /// <inheritdoc />
    public async Task<AgentSpendReading?> ReadAsync(Guid? entryId, CancellationToken cancellationToken = default)
    {
        if (limits() is not { } reader) return null;

        var reading = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);

        return new AgentSpendReading(reading.BudgetReached, entryId is { } entry && reading.CapReached(entry));
    }
}
