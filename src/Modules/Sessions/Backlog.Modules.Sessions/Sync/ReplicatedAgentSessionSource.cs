using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Sessions.Sync;

/// <summary>
/// The sessions other environments have reported, as a second implementation of
/// <see cref="IAgentSessionSource"/>. It reads the store Sync's <c>SessionSyncSession</c> fills,
/// never the network, and re-reads on every call.
/// </summary>
/// <remarks>Feature: .devbook/domain/sessions/features.md#sessions-from-another-machine</remarks>
public sealed class ReplicatedAgentSessionSource : IAgentSessionSource
{
    /// <summary>The name the surface would be told could not be read. Unused: an
    /// unreadable cache reads as empty and the next pull refills it.</summary>
    internal const string SourceName = "Replicated sessions";

    private readonly IReplicatedSessionStore _store;
    private readonly IAppFeatureSettings _features;
    private readonly TimeProvider _time;
    private readonly OwnEnvironment _own;

    /// <param name="thisDevice">Which machine id the service gave this device, so
    /// its own records can be told apart. Optional: a head that composed no
    /// credential store stamps every record with the id it carries.</param>
    /// <param name="identity">The id the local readers stamp this machine's sessions
    /// with, which its own records take in place of the service's.</param>
    public ReplicatedAgentSessionSource(
        IReplicatedSessionStore store,
        IAppFeatureSettings features,
        TimeProvider time,
        IThisDevice? thisDevice = null,
        IDeviceIdentitySource? identity = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(time);

        _store = store;
        _features = features;
        _time = time;
        _own = new OwnEnvironment(thisDevice, identity);
    }

    /// <summary>The newest records this device has been told about, as sessions; empty while
    /// sync is off.</summary>
    /// <remarks>Rule: .devbook/domain/sessions/requirements.md#requirement-no-session-from-another-machine-shows-while-sync-is-off</remarks>
    public Task<AgentSessionCatalog> GetSessionsAsync(CancellationToken cancellationToken = default) =>
        GetSessionsAsync(AgentSessionQuery.Newest, cancellationToken);

    /// <summary>
    /// The held records, in the shape the query asks for; empty while sync is off.
    /// <para>
    /// The <see cref="AgentSessionQuery.Newest"/> shape is cut to
    /// <see cref="ReplicatedSessionLimits.PerEnvironmentPerAgent"/> per environment per
    /// agent; a horizon reading is everything held since the horizon.
    /// </para>
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/domain.session-log.invariants.md#invariant-a-reading-since-a-horizon-is-never-capped-by-the-session-limit</remarks>
    public Task<AgentSessionCatalog> GetSessionsAsync(AgentSessionQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (!_features.IsEnabled(SyncFeatures.Sync))
        {
            return Task.FromResult(AgentSessionCatalog.Empty);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var held = _store.Current;
        var now = _time.GetUtcNow();

        var sessions = Select(held, query)
            .Select(entry => SessionRecordMapping.ToSession(entry, now, _own.EnvironmentFor(entry)))
            .ToList();

        var beyondRetention = query.Horizon is { } horizon && horizon < now - ReplicatedSessionLimits.History;

        return Task.FromResult(new AgentSessionCatalog(
            sessions,
            // Nothing is named unreadable. A feed this device could not read is a
            // failed cycle the worker reports, not a source the pane should
            // describe as broken — the records it already holds are as readable as
            // they ever were.
            [],
            // What the cap discarded is added back in wherever the question reaches
            // it, because Discovered means "how many there were before the cap" and
            // a store that under-reported it would let a truncated list render as
            // the whole history. For the newest shape that is what the cap cut at
            // read time plus what earlier merges discarded; for a horizon inside the
            // retention it is nothing at all.
            query.IsNewest ? held.Entries.Count + held.Dropped
                : beyondRetention ? sessions.Count + held.Dropped
                : sessions.Count));
    }

    private static IEnumerable<SessionRecordEntry> Select(ReplicatedSessions held, AgentSessionQuery query) =>
        query.Horizon is { } horizon
            ? held.Entries.Where(entry => entry.Record.LastActivityAt >= horizon)
            : held.Entries
                .GroupBy(entry => (entry.MachineId, entry.Record.AgentKind))
                .SelectMany(group => group
                    .OrderByDescending(entry => entry.Record.LastActivityAt)
                    .Take(ReplicatedSessionLimits.PerEnvironmentPerAgent));
}
