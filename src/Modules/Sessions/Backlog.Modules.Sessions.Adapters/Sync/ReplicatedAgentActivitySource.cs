using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Sessions.Adapters.Sync;

/// <summary>
/// What other environments' agents were doing, answered as a second
/// implementation of <see cref="IAgentActivitySource"/>.
/// <para>
/// <see cref="ReplicatedAgentSessionSource"/>'s twin, for the second of the two
/// ports the Sessions context publishes. That one answers the cheap question —
/// which sessions there were — from the records the pull loop wrote; this
/// answers the expensive one — when an agent was producing — from the same
/// records, because the intervals travel on them. It is the widening
/// <c>LocalAgentActivitySource</c> was shaped for: that source answers a port,
/// and a second implementation of the port answers for a fleet without the local
/// reader changing to make room.
/// </para>
/// <para>
/// <strong>Cheap here, unlike its local counterpart.</strong> The local source
/// earns its separate port by parsing hundreds of megabytes of transcript; this
/// one walks a list already in memory. The port is still the right one to answer,
/// because Insights asks through it and asks for a horizon, and the
/// intervals on the wire were folded by the machine that could afford to — which
/// is the whole reason they travel.
/// </para>
/// <para>
/// It lives in the Sessions adapters rather than in the module's screens for the reason its twin
/// does: producing an <see cref="AgentSessionActivity"/> from a
/// <c>SessionRecordEntry</c> needs both contexts' published surfaces, and
/// <c>ModuleBoundaryTests</c> forbids <c>Backlog.Modules.Sessions.UI</c>
/// referencing <c>Backlog.Modules.Sync.Abstractions</c>. The join is pushed down
/// into the context's adapters, which may see both (local ADR 0078).
/// </para>
/// </summary>
public sealed class ReplicatedAgentActivitySource : IAgentActivitySource
{
    private readonly IReplicatedSessionStore _store;
    private readonly IAppFeatureSettings _features;
    private readonly OwnEnvironment _own;

    /// <summary>No <see cref="TimeProvider"/>, for the reason the local source has
    /// none: this reads recorded instants against a horizon the caller states, and
    /// never asks what time it is.</summary>
    /// <param name="pairedDevice">As on <see cref="ReplicatedAgentSessionSource"/>.</param>
    /// <param name="identity">As on <see cref="ReplicatedAgentSessionSource"/>.</param>
    public ReplicatedAgentActivitySource(
        IReplicatedSessionStore store,
        IAppFeatureSettings features,
        IPairedDevice? pairedDevice = null,
        IDeviceIdentitySource? identity = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(features);

        _store = store;
        _features = features;
        _own = new OwnEnvironment(pairedDevice, identity);
    }

    /// <summary>
    /// Every record this device has been told about that carries activity inside
    /// the horizon, as activity records.
    /// <para>
    /// <strong>The flag is read here and not only by the loop</strong>, exactly as
    /// the session twin reads it: switching sync off has to take the other
    /// machines' figures off the Insights view, not merely stop new ones arriving. The
    /// cache is left on disk, so switching it back on shows what was already there.
    /// </para>
    /// <para>
    /// <see cref="AgentActivityLog.Unreadable"/> is empty — a feed this device
    /// could not read is a failed cycle the worker reports, not a source the
    /// surface should describe as broken. <see cref="AgentActivityLog.Subagents"/>
    /// is empty because sub-agent activity does not travel: a concurrency figure
    /// stays a figure about this machine, and an empty list here is that fact
    /// rather than a gap. <see cref="AgentActivityLog.IdleAfter"/> is
    /// <see cref="TimeSpan.Zero"/>, which means "no opinion" and not "zero
    /// minutes": the fold that produced these intervals ran on the pushing machine
    /// with that machine's threshold, which is assumed to be the same one this
    /// build folds with rather than carried as a field of its own. The composite
    /// that merges this source with the local one skips a zero and names the local
    /// source's number instead.
    /// </para>
    /// <para>
    /// Synchronous work behind an async signature, and deliberately not wrapped in
    /// <see cref="Task.Run"/>: the store holds its records in memory, and the port
    /// is async because the local reader has files to open.
    /// </para>
    /// </summary>
    public Task<AgentActivityLog> GetActivityAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default)
    {
        if (!_features.IsEnabled(SyncFeatures.Sync))
        {
            return Task.FromResult(new AgentActivityLog([], [], since, TimeSpan.Zero));
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Skipped ahead of the mapping on the mapping's own test: the store keeps
        // twenty-six weeks and a window is usually one, so most records finished long
        // before it, and SessionRecordMapping.HasActivityAfter spares them the sorting
        // and copying. Not LastActivityAt against the horizon, which reads cheaper and
        // is wrong: a live session's activity time is its liveness file's write time
        // and its runs come off the transcript, measured written up to two and a half
        // hours later, so a record can stop being active before the window and still
        // have a run ending inside it.
        var sessions = _store.Current.Entries
            .Where(entry => SessionRecordMapping.HasActivityAfter(entry.Record, since))
            .Select(entry => SessionRecordMapping.ToActivity(entry, since, _own.EnvironmentFor(entry)))
            .OfType<AgentSessionActivity>()
            .ToList();

        return Task.FromResult(new AgentActivityLog(sessions, [], since, TimeSpan.Zero));
    }
}
