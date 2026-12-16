using Backlog.Infrastructure.Cosmos;
using Backlog.Infrastructure.Cosmos.Extensions;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.Annotations;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.AssertionReplays;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.ConnectorCredentials;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.DevbookSubjects;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.Devices;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.FactoryConfigurations;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.KnowledgeEvents;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.Notifications;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.PairingCodes;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.Sessions;
using Backlog.Modules.Sync.Api.Adapters.Cosmos.Tasks;
using Backlog.Modules.Sync.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Backlog.Modules.Sync.Api.Adapters.Extensions;

/// <summary>
/// Wires the sync service's Cosmos-backed stores into a host — or, deliberately, nothing.
/// <para>
/// One method for every container: the stores share the account's one client, which
/// <see cref="CosmosClientRegistration"/> registers once (local ADR 0005 §Storage,
/// §Identity). The stores themselves are Sync's (local ADR 0074 §2).
/// </para>
/// </summary>
public static class CosmosReplicaRegistration
{
    /// <summary>
    /// Registers the Cosmos client and the stores that read it — the replicas, the device registry,
    /// the pairing-code, connector-credential and assertion-replay stores.
    /// <para>
    /// In Development it no-ops when Cosmos is not configured, so the module's in-memory
    /// <c>TryAddSingleton</c>s stand and endpoint tests and a bare <c>dotnet run</c> need no emulator.
    /// Anywhere else it throws, since after startup a memory-backed adapter looks like a working one.
    /// Rule: .devbook/arc42/adr/guidelines/0018-configuration-and-options-binding.md
    /// </para>
    /// <para>
    /// Call it before <c>AddSyncModule()</c>; the module's registrations are <c>TryAdd</c>s, so
    /// whichever runs first wins.
    /// </para>
    /// </summary>
    public static TBuilder AddCosmosReplicas<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);

        if (!builder.TryAddCosmosClient())
        {
            if (!builder.Environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    $"Cosmos is not configured. Set the '{CosmosOptions.ConnectionName}' connection string or "
                    + $"'{CosmosClientRegistration.AccountEndpointKey}'. Only a Development run may fall back to the in-memory replicas, "
                    + "which lose every owner's tasks and session records when the process ends.");
            }

            return builder;
        }

        // Add, not TryAdd: these are the concrete registrations, and the
        // in-memory ones are what step aside for them. Which is also why the call
        // order in the summary above is not a style note — a TryAdd that ran
        // first would leave the service talking to a dictionary while Cosmos sat
        // there.
        builder.Services.AddSingleton<ITaskReplica, CosmosTaskReplica>();
        builder.Services.AddSingleton<ISessionReplica, CosmosSessionReplica>();
        builder.Services.AddSingleton<IAnnotationReplica, CosmosAnnotationReplica>();
        builder.Services.AddSingleton<IDevbookSubjectReplica, CosmosDevbookSubjectReplica>();
        builder.Services.AddSingleton<IFactoryConfigurationReplica, CosmosFactoryConfigurationReplica>();
        builder.Services.AddSingleton<IKnowledgeEventReplica, CosmosKnowledgeEventReplica>();
        builder.Services.AddSingleton<INotificationReplica, CosmosNotificationReplica>();
        builder.Services.AddSingleton<IDeviceRegistry, CosmosDeviceRegistry>();
        builder.Services.AddSingleton<IPairingCodeStore, CosmosPairingCodeStore>();

        // The remote connector's client secret hash and refresh tokens (local ADR 0058 §8):
        // both outlive a restart of a service that scales to zero. Its authorization steps
        // live minutes and stay with the module's in-memory store, like enrolment tickets.
        builder.Services.AddSingleton<IConnectorClientStore, CosmosConnectorClientStore>();
        builder.Services.AddSingleton<IConnectorRefreshTokenStore, CosmosConnectorRefreshTokenStore>();

        // Spent device assertion ids (local ADR 0058 §2), shared by every instance of the
        // service so a restart or a second revision does not forget them.
        builder.Services.AddSingleton<IAssertionReplayCache, CosmosAssertionReplayCache>();

        // The code and replay stores stamp each document's ttl from the clock. The module
        // registers the same default, but this call is meant to stand on its
        // own, so it does not rely on being followed by AddSyncModule for it.
        builder.Services.TryAddSingleton(TimeProvider.System);

        return builder;
    }
}
