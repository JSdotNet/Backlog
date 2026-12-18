using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Backlog.Infrastructure.Cosmos;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Ports;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Backlog.Modules.Sync.Api.Adapters.Cosmos.Sessions;

/// <summary>
/// The session replica, in Cosmos DB (local ADR 0005 §Session records): one container,
/// partitioned on <c>/ownerId</c>, whole records in and out, and no query at all — the reading
/// device answers its fleet view from its own session log.
/// <para>
/// The container is resolved lazily, as in <see cref="Tasks.CosmosTaskReplica"/>, and never created
/// here: the AppHost and <c>infra/sync/main.bicep</c> create it with its indexing policy and
/// twelve-month <c>defaultTtl</c>.
/// </para>
/// </summary>
internal sealed partial class CosmosSessionReplica :ISessionReplica
{
    private const string UnavailableMessage = "The session replica is not available yet. Try again shortly.";

    private readonly CosmosContainerHandle _container;
    private readonly CosmosOptions _options;
    private readonly ILogger<CosmosSessionReplica> _log;

    public CosmosSessionReplica(
        IServiceProvider services,
        IOptions<CosmosOptions> options,
        ILogger<CosmosSessionReplica> log)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value;
        _log = log;

        // Resolved on first use, for the reasons CosmosContainerHandle records
        // and every adapter in this project shares.
        _container = ReplicaContainers.Open(
            services,
            _options.DatabaseName,
            _options.SessionsContainerName,
            UnavailableMessage);
    }

    public async Task<int> Append(
        OwnerScope scope,
        IReadOnlyList<SessionRecord> records,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);

        if (records.Count == 0)
        {
            return 0;
        }

        var container = await ContainerAsync(cancellationToken).ConfigureAwait(false);
        var partition = new PartitionKey(ReplicaDocumentSerialization.Key(scope.OwnerId.Value));

        // One request per record rather than a transactional batch. The batch is
        // capped at a hundred operations and is all-or-nothing, and a push from a
        // machine that has been offline all day is neither: a single unlucky
        // record must not send the rest back.
        //
        // An upsert rather than a create, and that is what append-only means for
        // a single-writer feed: a still-running session reports later evidence
        // under the same key, replacing this machine's own record for it and
        // moving it to the end of the feed. The key begins with this machine's
        // device id, so the write cannot reach another machine's record for the
        // same session even if two machines somehow issued the same session id.
        //
        // Several records at once, and never two upserts to one key: a batch
        // that carries one key twice still ends with the later copy stored,
        // because ReplicaWrites writes one key's records in the order sent.
        return await ReplicaWrites.WriteAllAsync(
            records,
            record => SessionRecordKey.For(scope.DeviceId.Value, record),
            async (record, token) =>
            {
                try
                {
                    await container.UpsertItemAsync(
                        SessionDocumentFactory.From(scope, record),
                        partition,
                        cancellationToken: token).ConfigureAwait(false);

                    return true;
                }
                catch (CosmosException failure)
                {
                    // Every CosmosException, not only the ones that mean "not there
                    // yet". Anything left unclassified would be a 500 with no code on
                    // it (inherited ADR 0017), and the batch carrying that record
                    // would fail on every run for ever.
                    throw Fault(failure);
                }
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<SessionReplicaPage> ReadChanges(
        OwnerId owner,
        SessionReplicaCursor? cursor,
        int maxItems,
        CancellationToken cancellationToken = default)
    {
        // The caller is what verifies a cursor against the token's owner, and it
        // has to have done so before this point. A mismatch here is a bug rather
        // than a request somebody made, so it throws: returning an empty page
        // would look exactly like a drained feed and hide it.
        if (cursor is { } resume && resume.Owner != owner)
        {
            throw new InvalidOperationException(
                "The cursor belongs to another owner. Verify it against the caller before it gets here.");
        }

        var key = ReplicaDocumentSerialization.Key(owner.Value);

        // Beginning rather than Now when there is no cursor: a device that has
        // just paired has to receive the session history the owner already has,
        // and the model has no separate bootstrap path.
        var startFrom = cursor is { } from
            ? ChangeFeedStartFrom.ContinuationToken(from.Continuation)
            : ChangeFeedStartFrom.Beginning(FeedRange.FromPartitionKey(new PartitionKey(key)));

        // The stream iterator, not GetChangeFeedIterator<T>. A change feed's
        // HasMoreResults is permanently true, so the typed iterator reports a
        // drained feed only as an empty page and cannot say whether it is caught
        // up or merely between batches. The stream form hands back the
        // ResponseMessage, whose 304 is the documented "nothing since your
        // cursor" signal — and on this feed that is the ordinary answer, because
        // a fleet nobody is working on writes nothing for hours.
        var container = await ContainerAsync(cancellationToken).ConfigureAwait(false);
        using var iterator = container.GetChangeFeedStreamIterator(
            startFrom,
            ChangeFeedMode.Incremental,
            new ChangeFeedRequestOptions { PageSizeHint = maxItems });

        ResponseMessage response;
        try
        {
            response = await iterator.ReadNextAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (CosmosException failure)
        {
            throw failure.StatusCode is HttpStatusCode.BadRequest ? ReplicaFailures.Expired(failure) : ReplicaFailures.Unavailable(UnavailableMessage, failure);
        }

        using (response)
        {
            // The 304 is not propagated. It carries no body and therefore no
            // cursor, and the feed's position advances whether or not anything
            // was there — so a client handed a 304 would keep its old cursor and
            // rescan from it on every poll for as long as the replica stays
            // quiet. The endpoint answers 200 with an empty list, the new cursor,
            // and hasMore false.
            if (response.StatusCode is HttpStatusCode.NotModified)
            {
                return Page([], owner, response.ContinuationToken, drained: true);
            }

            if (response.StatusCode is HttpStatusCode.BadRequest)
            {
                throw ReplicaFailures.Expired(null);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new SyncReplicaException(
                    SyncErrorCodes.ReplicaUnavailable,
                    UnavailableMessage);
            }

            var documents = Read(response.Content);

            // Belt against the SDK changing what a continuation token means. A
            // resumed feed is constrained by the range embedded in the token and
            // not by anything this call passes, so if that ever stops being one
            // owner's partition, the whole page is discarded rather than half of
            // somebody else's session history being handed out — and the
            // continuation goes with it, because it names the range those
            // documents came from.
            if (documents.Any(document => !string.Equals(document.OwnerId, key, StringComparison.Ordinal)))
            {
                ForeignPartitionPageDiscarded(_log, key);

                return Discarded(owner);
            }

            return Page(documents, owner, response.ContinuationToken, drained: false);
        }
    }

    private static IReadOnlyList<SessionDocument> Read(Stream content)
    {
        var page = JsonSerializer.Deserialize<ChangeFeedPage>(content, ReplicaDocumentSerialization.Options);

        return page?.Documents ?? [];
    }

    /// <summary>
    /// Builds the page, including the cursor a drained feed still gets.
    /// <para>
    /// <paramref name="drained"/> alone decides <c>HasMore</c>: Cosmos returns short pages near its
    /// response size limit, so counting would end a catch-up at the first short page.
    /// </para>
    /// </summary>
    internal static SessionReplicaPage Page(
        IReadOnlyList<SessionDocument> documents,
        OwnerId owner,
        string? continuation,
        bool drained)
    {
        List<SessionRecordEntry> entries =
        [
            .. documents.Select(SessionDocumentFactory.ToEntry).OfType<SessionRecordEntry>(),
        ];

        return new SessionReplicaPage(
            entries,
            new SessionReplicaCursor(owner, continuation ?? string.Empty),
            !drained);
    }

    /// <summary>
    /// The page returned when a feed range answered with somebody else's documents: nothing, and
    /// <b>no continuation</b>.
    /// <para>
    /// That range's token, signed for this caller, would pin them to a range they can never read; an
    /// empty continuation restarts the next pull from the beginning, the safe direction to fail in.
    /// </para>
    /// </summary>
    internal static SessionReplicaPage Discarded(OwnerId owner) =>
        Page([], owner, continuation: null, drained: true);

    /// <summary>
    /// What a Cosmos failure becomes on the way out: a coded problem a client can branch on, never an
    /// unclassified 500 — a record the store will not take (no retry helps), throttling that outlived
    /// the SDK's own retries (worth coming back for), or the store not reachable.
    /// <para>
    /// The first should be unreachable, since <c>SyncRequestLimits</c> bounds every field well below
    /// Cosmos's two-megabyte ceiling; it is still answered apart so a caller never retries a record
    /// that will be refused every time.
    /// </para>
    /// </summary>
    internal static SyncReplicaException Fault(CosmosException failure)
    {
        ArgumentNullException.ThrowIfNull(failure);

        return failure.StatusCode switch
        {
            HttpStatusCode.RequestEntityTooLarge => new SyncReplicaException(
                SyncErrorCodes.SessionTooLarge,
                "That session record is too large for the replica to store.",
                failure),

            HttpStatusCode.TooManyRequests => new SyncReplicaException(
                SyncErrorCodes.ReplicaBusy,
                "The session replica is busy. Try again shortly.",
                failure),

            _ => ReplicaFailures.Unavailable(UnavailableMessage, failure),
        };
    }

    /// <summary>The container, resolved once. Internal rather than private so
    /// that the activity the client is constructed under can be asserted without
    /// a call that would then try to reach Cosmos.</summary>
    internal Container Container() => _container.Container();

    private ValueTask<Container> ContainerAsync(CancellationToken cancellationToken) =>
        _container.ContainerAsync(cancellationToken);

    /// <summary>The envelope a change feed page arrives in. Only the documents
    /// are read; the <c>_rid</c> and <c>_count</c> beside them say nothing this
    /// adapter cannot see for itself.</summary>
    private sealed record ChangeFeedPage(
        [property: JsonPropertyName("Documents")] IReadOnlyList<SessionDocument> Documents);

    [LoggerMessage(Level = LogLevel.Error, Message = "A session change feed page for owner {OwnerId} contained documents from another partition. Discarding it.")]
    private static partial void ForeignPartitionPageDiscarded(ILogger logger, string ownerId);
}
