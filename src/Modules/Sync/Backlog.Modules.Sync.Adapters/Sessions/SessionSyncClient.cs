using System.Net.Http.Json;

using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Sync.Adapters.Sessions;

/// <summary>
/// The two directions of session replication, as this device calls them: push a
/// batch of this machine's records, pull the owner's session feed from a cursor.
/// <para>
/// The same shape as <see cref="TaskSyncClient"/> to the letter, mapping answers through
/// <see cref="SyncHttp"/>, so a screen never branches on a code only one half produces.
/// Transport only: the sanitization stays in the Sessions adapters, testable without a socket.
/// </para>
/// <para>
/// Neither call names a machine: the service stamps it from this device's token, so a
/// caller cannot write a record attributed to another box.
/// </para>
/// </summary>
/// <remarks>Decision: local ADR 0005 §Session records</remarks>
public sealed class SessionSyncClient
{
    /// <summary>What a pull asks for when the caller does not say — the same
    /// number the endpoint would have defaulted to. Written here as well so a
    /// reader of the loop can see the page size it is looping over, and
    /// deliberately not read as the end of the feed: the contract says a page
    /// size is a hint to the store, not a promise.</summary>
    public const int DefaultMaxItems = 100;

    private readonly HttpClient _http;

    public SessionSyncClient(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);

        _http = http;
    }

    /// <summary>
    /// Appends a batch of this machine's session records to the owner's replica.
    /// <para>
    /// Safe to send twice with no idempotency key: the document key is derived from the
    /// machine, the agent and the session id, so the same record lands on the same document.
    /// The pipeline still sends it once, with one long attempt and no retry.
    /// </para>
    /// </summary>
    /// <remarks>Term: .devbook/domain/sync/domain.md#session-record-key</remarks>
    public async Task<Result<PushSessionsResponse>> PushAsync(
        IReadOnlyList<SessionRecord> records,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);

        return await SyncHttp.SendAsync<PushSessionsResponse>(
            () => _http.PostAsJsonAsync(
                SyncRoutes.Absolute(SyncRoutes.Sessions),
                new PushSessionsRequest(records),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads one page of the owner's session feed.
    /// </summary>
    /// <param name="since">The cursor the previous page handed back, or null to
    /// start from the beginning — which is what a freshly paired device sends,
    /// and what a device sends again after the service says its cursor has
    /// expired.</param>
    /// <param name="maxItems">How many records to ask for. The service clamps
    /// this to its own maximum, so a larger number is a request rather than a
    /// promise.</param>
    public async Task<Result<PullSessionsResponse>> PullAsync(
        string? since,
        int maxItems = DefaultMaxItems,
        CancellationToken cancellationToken = default) =>
        await SyncHttp.SendAsync<PullSessionsResponse>(
            () => _http.GetAsync(ReplicaRoutes.PullRoute(SyncRoutes.Sessions, since, maxItems), cancellationToken),
            cancellationToken).ConfigureAwait(false);
}
