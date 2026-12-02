using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Backlog.Infrastructure.Cosmos.Extensions;

/// <summary>
/// Wires the one Cosmos client for the account into a host — the client, its
/// options and the readiness gate every container handle waits on — and no
/// store. The stores that read it are a context's adapters (local ADR 0074 §2),
/// and they call this before registering themselves.
/// <para>
/// One client for the account rather than one per store, and the reason is the
/// client rather than tidiness: registering it twice would build two connection
/// pools and two background endpoint refreshes against the same account, and
/// whichever registration ran second would be the one anything resolved.
/// </para>
/// </summary>
public static class CosmosClientRegistration
{
    /// <summary>
    /// Where the account endpoint may be named instead of by a connection
    /// string. A deployed service is given a connection string by its host; a
    /// developer pointing at their own account has an endpoint and a managed
    /// identity and no string to paste.
    /// </summary>
    public const string AccountEndpointKey = $"{CosmosOptions.SectionName}:AccountEndpoint";

    /// <summary>
    /// Binds <see cref="CosmosOptions"/> and, when the account is configured —
    /// by the <see cref="CosmosOptions.ConnectionName"/> connection string or by
    /// <see cref="AccountEndpointKey"/> — registers the client and the account
    /// gate. Returns whether it did: what an unconfigured account means (a
    /// Development fallback, or a defect) is the caller's to say, because only
    /// the caller knows what stands in for the stores it would have registered.
    /// </summary>
    public static bool TryAddCosmosClient(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<CosmosOptions>()
            .Bind(builder.Configuration.GetSection(CosmosOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var connectionString = builder.Configuration.GetConnectionString(CosmosOptions.ConnectionName);
        var accountEndpoint = builder.Configuration[AccountEndpointKey];

        if (string.IsNullOrWhiteSpace(connectionString) && string.IsNullOrWhiteSpace(accountEndpoint))
        {
            return false;
        }

        builder.AddAzureCosmosClient(
            CosmosOptions.ConnectionName,
            settings =>
            {
                if (string.IsNullOrWhiteSpace(connectionString) && Uri.TryCreate(accountEndpoint, UriKind.Absolute, out var endpoint))
                {
                    // No key and no string: the deployed service reaches Cosmos
                    // with a managed identity, and the endpoint is the whole of
                    // what it needs to be told.
                    settings.AccountEndpoint = endpoint;
                }
            },
            (_, options) =>
            {
                // Mandatory, and the single easiest thing here to leave out. The
                // v3 SDK serialises with Newtonsoft by default, which ignores
                // every [JsonPropertyName] on the document types — including the
                // ones that make OwnerId serialise as the /ownerId partition key
                // the two replica containers are created on, and `id` as the
                // one the device and pairing-code containers use. Omitting this
                // line does not fail: it silently writes documents with no
                // partitioning that matches the containers the bicep declares,
                // and on `sessions` it also writes documents that match none of
                // the five paths that container indexes.
                options.UseSystemTextJsonSerializerWithOptions = ReplicaDocumentSerialization.Options;

                // Resilience per inherited ADR 0015. The standard HTTP resilience
                // handler does not reach this dependency — CosmosClient owns its
                // own transport and never goes through IHttpClientFactory — so
                // the timeout and the retry policy have to be stated on the
                // client itself or there is none.
                //
                // Nine rate-limit retries, the SDK's own default, inside the same
                // ten-second wait. A push writes eight documents of one owner at
                // once (ReplicaWrites), all on one logical partition of a
                // serverless account, so a large push can meet its burst limit;
                // a 429 that outlives these retries fails the whole push as
                // sync.replica_busy and costs the device a sync cycle.
                options.RequestTimeout = TimeSpan.FromSeconds(10);
                options.MaxRetryAttemptsOnRateLimitedRequests = 9;
                options.MaxRetryWaitTimeOnRateLimitedRequests = TimeSpan.FromSeconds(10);

                // Gateway rather than Direct: it is one HTTPS port outbound,
                // which is what a container app and a developer behind a
                // corporate proxy can both actually make, and the extra hop costs
                // a few milliseconds on a workload that syncs a person's tasks.
                options.ConnectionMode = ConnectionMode.Gateway;
            });

        // One gate for the account, shared by every store: they reach one
        // client, so one probe answers for all of them.
        builder.Services.AddSingleton<CosmosAccountGate>();

        return true;
    }
}
