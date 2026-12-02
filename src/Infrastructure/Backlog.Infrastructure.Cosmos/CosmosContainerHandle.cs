using System.Diagnostics;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Infrastructure.Cosmos;

/// <summary>
/// One container, resolved on first use — the one thing every adapter in this
/// project does the same way, said once.
/// <para>
/// Lazy rather than resolved in the constructor: the adapters are singletons
/// built while the emulator may still be starting — the AppHost deliberately
/// does not wait on it, it is a 2.5 GB image with a cold start measured in
/// minutes — and a failure to reach Cosmos must surface as a 503 on the call
/// that needed it rather than as a service that would not start. Nothing is
/// created here either: the database and every container come from the AppHost
/// locally and from <c>infra/sync/main.bicep</c> deployed, and a service that
/// could create its own containers would create them without the TTLs and
/// indexing policies that file sets.
/// </para>
/// <para>
/// PublicationOnly, and that mode is doing real work. The default
/// ExecutionAndPublication caches the exception as well as the value: once the
/// factory throws, every later <c>.Value</c> rethrows that same instance and the
/// factory never runs again, so a service that started a second before its
/// store would answer 503 for the life of the process. That is worse than
/// failing to start, because Container Apps restarts a container that died and
/// never one that is answering. PublicationOnly runs the factory again for the
/// next caller; the cost is that two callers racing may both build one, and the
/// loser's is discarded.
/// </para>
/// <para>
/// Lazy has a consequence, and this is it. The client singleton is built inside
/// whichever request needed Cosmos first, and the SDK starts a background
/// endpoint refresh when it is constructed. A timer captures the
/// ExecutionContext it was started on and <see cref="Activity.Current"/>
/// travels in that context, so the refresh five minutes later reports itself
/// as a child of that one push: the <c>sync.push_tasks</c> trace then measures
/// 300 seconds and every latency percentile read off it is a fiction. Clearing
/// <see cref="Activity.Current"/> for the length of the construction is what
/// unparents it. Not <see cref="ExecutionContext.SuppressFlow"/>, which stops
/// the whole context flowing and would take the cancellation and logging
/// scopes with it, and not eager construction, which would trade this for a
/// service that cannot start before its emulator. Only the first caller of any
/// adapter pays this; the client itself is a singleton all of them resolve.
/// </para>
/// </summary>
public sealed class CosmosContainerHandle
{
    private readonly IServiceProvider _services;
    private readonly Lazy<Container> _container;
    private readonly Func<Exception?, Exception> _unavailable;

    /// <param name="services">Where the <see cref="CosmosClient"/> singleton is
    /// resolved from, on first use rather than now.</param>
    /// <param name="databaseName">The database, from <see cref="CosmosOptions"/>.</param>
    /// <param name="containerName">The container, from <see cref="CosmosOptions"/>.</param>
    /// <param name="unavailable">The failure a caller is told when the container
    /// cannot be resolved or the account has not answered, given the cause when
    /// there is one. The adapter's own: it names which store it was, in words
    /// safe to show a person, and is coded the way the port it answers says a
    /// missing store is.</param>
    public CosmosContainerHandle(
        IServiceProvider services,
        string databaseName,
        string containerName,
        Func<Exception?, Exception> unavailable)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(unavailable);

        _services = services;
        _unavailable = unavailable;
        _container = new Lazy<Container>(() =>
        {
            var ambient = Activity.Current;
            Activity.Current = null;

            try
            {
                return services
                    .GetRequiredService<CosmosClient>()
                    .GetContainer(databaseName, containerName);
            }
            finally
            {
                // The caller is mid-request and the rest of it belongs on the
                // trace it arrived on.
                Activity.Current = ambient;
            }
        }, LazyThreadSafetyMode.PublicationOnly);
    }

    /// <summary>The container, once the account has answered — or the adapter's
    /// unavailable failure within the readiness budget when it has not. Every operation goes
    /// through this rather than <see cref="Container()"/>: resolving a container
    /// does no IO, so on its own it never notices an account that is not there,
    /// and the operation that does notice waits a minute to say so. See
    /// <see cref="CosmosAccountGate"/>.</summary>
    public async ValueTask<Container> ContainerAsync(CancellationToken cancellationToken)
    {
        await _services.GetRequiredService<CosmosAccountGate>()
            .WaitUntilReachable(_unavailable, cancellationToken)
            .ConfigureAwait(false);

        return Container();
    }

    /// <summary>The container, resolved once. A failure to build it is the
    /// store not being reachable, which is the ordinary state of the first
    /// minutes of a local run, so it goes out as the adapter's unavailable
    /// failure rather than as whatever the SDK threw.</summary>
    public Container Container()
    {
        try
        {
            return _container.Value;
        }
        catch (Exception failure)
        {
            throw _unavailable(failure);
        }
    }
}
