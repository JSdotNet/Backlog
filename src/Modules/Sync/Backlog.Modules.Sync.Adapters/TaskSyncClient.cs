using System.Net.Http.Json;

using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Adapters;

/// <summary>
/// The two directions of task replication, as this device calls them: push a
/// batch of changes, pull the owner's change feed from a cursor. Transport only:
/// state, progress and conflicts live in <see cref="TaskSyncSession"/>,
/// <see cref="ITaskSyncStateStore"/> and <see cref="TaskFeedMerge"/>. Failures follow
/// <see cref="SyncHttp"/>'s convention. Neither call names an owner or a device.
/// </summary>
/// <remarks>Rule: .devbook/domain/sync/requirements.md#requirement-every-sync-call-is-scoped-to-the-tokens-owner</remarks>
public sealed class TaskSyncClient
{
    /// <summary>What a pull asks for when the caller does not say — the same
    /// number the endpoint would have defaulted to. Written here as well so a
    /// reader of the loop can see the page size it is looping over.</summary>
    public const int DefaultMaxItems = 100;

    private readonly HttpClient _http;

    public TaskSyncClient(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);

        _http = http;
    }

    /// <summary>
    /// Writes a batch of changes into this owner's replica. Safe to send twice with
    /// no idempotency key: the replica takes whole documents under Change Precedence.
    /// </summary>
    /// <remarks>
    /// The pipeline still never retries a push: a second answer refuses what the first
    /// landed, so its accepted count would fall short of what the replica holds.
    /// Rule: .devbook/domain/sync/domain.invariants.md#invariant-the-later-stamp-wins-and-a-tombstone-wins-a-tie
    /// </remarks>
    public async Task<Result<PushTasksResponse>> PushAsync(
        IReadOnlyList<TaskChange> changes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changes);

        return await SyncHttp.SendAsync<PushTasksResponse>(
            () => _http.PostAsJsonAsync(
                SyncRoutes.Absolute(SyncRoutes.Tasks),
                new PushTasksRequest(changes),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads one page of this owner's change feed.
    /// </summary>
    /// <param name="since">The cursor the previous page handed back, or null to
    /// start from the beginning — which is what a freshly paired device sends,
    /// and what a device sends again after the service says its cursor has
    /// expired.</param>
    /// <param name="maxItems">How many changes to ask for. The service clamps
    /// this to its own maximum, so a larger number is a request rather than a
    /// promise.</param>
    public async Task<Result<PullTasksResponse>> PullAsync(
        string? since,
        int maxItems = DefaultMaxItems,
        CancellationToken cancellationToken = default) =>
        await SyncHttp.SendAsync<PullTasksResponse>(
            () => _http.GetAsync(ReplicaRoutes.PullRoute(SyncRoutes.Tasks, since, maxItems), cancellationToken),
            cancellationToken).ConfigureAwait(false);
}
