using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backlog.Modules.Sync.Adapters.KnowledgeEvents;

/// <summary>What one page did: how many events and series were written.</summary>
public sealed record KnowledgeEventMergeOutcome(int Applied);

/// <summary>
/// Reconciles a page of the owner's knowledge event feed with this device's events and series —
/// <see cref="DevbookSubjects.DevbookSubjectReplicaMerge"/>'s rules over Events' replication port.
/// Against the local copy, Events decides through <see cref="IEventReplication"/>.
/// <para>
/// A record this device cannot file, or of a kind this build does not know, is skipped and
/// named rather than thrown on. The <see cref="KnowledgeEventKinds.EventsArea"/> switch is
/// passed over silently: it is the phone's to read (local ADR 0050 §6).
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0050 §2</remarks>
public sealed partial class KnowledgeEventReplicaMerge
{
    private readonly IEventReplication _replication;
    private readonly ILogger _log;

    public KnowledgeEventReplicaMerge(IEventReplication replication, ILogger<KnowledgeEventReplicaMerge>? log = null)
    {
        ArgumentNullException.ThrowIfNull(replication);

        _replication = replication;
        _log = log ?? NullLogger<KnowledgeEventReplicaMerge>.Instance;
    }

    /// <summary>Whether <paramref name="inbound"/> is the later of two records for the same id —
    /// the three-field rule, static and pure so it can be asserted on its own.</summary>
    public static bool Wins(KnowledgeEventChangeRecord inbound, KnowledgeEventChangeRecord against)
    {
        ArgumentNullException.ThrowIfNull(inbound);
        ArgumentNullException.ThrowIfNull(against);

        if (inbound.ServerTimestamp != against.ServerTimestamp)
        {
            return inbound.ServerTimestamp > against.ServerTimestamp;
        }

        if (inbound.Change.UpdatedAt != against.Change.UpdatedAt)
        {
            return inbound.Change.UpdatedAt > against.Change.UpdatedAt;
        }

        return string.Compare(
            inbound.DeviceId.ToString("D"),
            against.DeviceId.ToString("D"),
            StringComparison.Ordinal) > 0;
    }

    /// <summary>Applies a page of the feed, reduced to one winner per id first, and answers how
    /// many documents it wrote.</summary>
    public async Task<KnowledgeEventMergeOutcome> ApplyAsync(
        IReadOnlyList<KnowledgeEventChangeRecord> page,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);

        var applied = 0;

        foreach (var record in Winners(page))
        {
            // The phone's switch, not this desktop's: a desktop keeps its own flag (local ADR 0050 §6).
            if (string.Equals(record.Change.Kind, KnowledgeEventKinds.EventsArea, StringComparison.Ordinal)) continue;

            var outcome = await _replication.OfferAsync(record.Change, cancellationToken).ConfigureAwait(false);

            if (outcome == EventReplicaOutcome.Taken)
            {
                applied++;
            }
            else if (outcome == EventReplicaOutcome.Unreadable)
            {
                LogUnreadableSkipped(_log, record.Change.Kind, record.Change.Id);
            }
        }

        return new KnowledgeEventMergeOutcome(applied);
    }

    private static IEnumerable<KnowledgeEventChangeRecord> Winners(IReadOnlyList<KnowledgeEventChangeRecord> page)
    {
        var winners = new Dictionary<Guid, KnowledgeEventChangeRecord>();

        foreach (var record in page)
        {
            if (!winners.TryGetValue(record.Change.Id, out var current) || Wins(record, current))
            {
                winners[record.Change.Id] = record;
            }
        }

        return winners.Values;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping {Kind} {Id} from the sync service: this device could not read it.")]
    private static partial void LogUnreadableSkipped(ILogger logger, string kind, Guid id);
}
