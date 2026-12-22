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
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.SharedKernel;

namespace Backlog.Modules.Sessions.Sync;

/// <summary>
/// What other environments' agents were doing, answered as a second
/// implementation of <see cref="IAgentActivitySource"/>, from the intervals the
/// replicated records carry. <see cref="ReplicatedAgentSessionSource"/>'s twin.
/// <para>
/// In the adapters because the join needs both Sessions' and Sync's published surfaces,
/// which <c>ModuleBoundaryTests</c> keeps out of the UI project (local ADR 0085 §11).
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
    /// <param name="thisDevice">As on <see cref="ReplicatedAgentSessionSource"/>.</param>
    /// <param name="identity">As on <see cref="ReplicatedAgentSessionSource"/>.</param>
    public ReplicatedAgentActivitySource(
        IReplicatedSessionStore store,
        IAppFeatureSettings features,
        IThisDevice? thisDevice = null,
        IDeviceIdentitySource? identity = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(features);

        _store = store;
        _features = features;
        _own = new OwnEnvironment(thisDevice, identity);
    }

    /// <summary>
    /// Every record this device has been told about that carries activity inside the horizon;
    /// nothing while sync is off. <see cref="AgentActivityLog.Unreadable"/> and
    /// <see cref="AgentActivityLog.Subagents"/> are empty: a failed pull is the worker's to report,
    /// and sub-agent activity does not travel. <see cref="AgentActivityLog.IdleAfter"/> is
    /// <see cref="TimeSpan.Zero"/>, meaning "no opinion".
    /// </summary>
    /// <remarks>Rule: .devbook/domain/sessions/requirements.md#requirement-no-session-from-another-machine-shows-while-sync-is-off</remarks>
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
