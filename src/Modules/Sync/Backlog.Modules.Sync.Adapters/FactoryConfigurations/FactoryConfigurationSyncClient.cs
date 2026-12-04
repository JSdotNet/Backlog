using System.Net.Http.Json;

using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Sync.Adapters.FactoryConfigurations;

/// <summary>
/// The two directions of factory configuration replication, as this device calls
/// them: push a batch of changes, pull the owner's factory feed from a cursor.
/// Transport and nothing else, on <see cref="DevbookSubjects.DevbookSubjectSyncClient"/>'s
/// terms, with the same failure convention: an expected 4xx comes back as a
/// failed result carrying the ProblemDetails <c>code</c>.
/// </summary>
public sealed class FactoryConfigurationSyncClient
{
    /// <summary>What a pull asks for when the caller does not say — the same
    /// number the endpoint would have defaulted to, and few, because one record
    /// may weigh more than a megabyte.</summary>
    public const int DefaultMaxItems = 10;

    private readonly HttpClient _http;

    public FactoryConfigurationSyncClient(HttpClient http)
    {
        ArgumentNullException.ThrowIfNull(http);

        _http = http;
    }

    /// <summary>Writes a batch of changes into this owner's replica. Safe to send
    /// twice: the replica takes a version once and refuses its echo.</summary>
    public async Task<Result<PushFactoryConfigurationsResponse>> PushAsync(
        IReadOnlyList<FactoryConfigurationChange> changes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changes);

        return await SyncHttp.SendAsync<PushFactoryConfigurationsResponse>(
            () => _http.PostAsJsonAsync(
                SyncRoutes.Absolute(SyncRoutes.FactoryConfigurations),
                new PushFactoryConfigurationsRequest(changes),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads one page of this owner's factory feed.</summary>
    /// <param name="since">The cursor the previous page handed back, or null to
    /// start from the beginning.</param>
    /// <param name="maxItems">How many changes to ask for; the service clamps it.</param>
    public async Task<Result<PullFactoryConfigurationsResponse>> PullAsync(
        string? since,
        int maxItems = DefaultMaxItems,
        CancellationToken cancellationToken = default) =>
        await SyncHttp.SendAsync<PullFactoryConfigurationsResponse>(
            () => _http.GetAsync(ReplicaRoutes.PullRoute(SyncRoutes.FactoryConfigurations, since, maxItems), cancellationToken),
            cancellationToken).ConfigureAwait(false);
}
