using Backlog.Modules.Sync.Adapters.Annotations;
using Backlog.Modules.Sync.Adapters.DevbookSubjects;
using Backlog.Modules.Sync.Adapters.FactoryConfigurations;
using Backlog.Modules.Sync.Adapters.KnowledgeEvents;
using Backlog.Modules.Sync.Adapters.Notifications;
using Backlog.Modules.Sync.Adapters.Sessions;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.SharedKernel;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sync.Adapters.Extensions;

/// <summary>
/// What a host registers to be able to talk to the sync service as a device.
/// </summary>
public static class SyncClientRegistration
{
    /// <summary>
    /// Registers the token pipeline and the pairing client against
    /// <paramref name="baseAddress"/>: the surface every head can compose. Task replication is
    /// <see cref="AddTaskSyncClient(IServiceCollection, Uri)"/>, because it needs an
    /// <see cref="ITaskReplication"/> the mobile heads do not have.
    /// <para>
    /// It registers no <see cref="IDeviceCredentialStore"/> or <see cref="ITaskSyncStateStore"/>:
    /// only the host knows which is right, and a default would make the wrong one silently work,
    /// such as two harnesses sharing one watermark.
    /// </para>
    /// <para>
    /// A host with data clients of its own chains <see cref="AddSyncPipeline"/> onto them so they
    /// carry the same token and stop with the rest when the service is newer than the app.
    /// </para>
    /// </summary>
    public static IServiceCollection AddSyncClient(this IServiceCollection services, Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddSyncClient(_ => baseAddress);
    }

    /// <summary>
    /// The same registration with the address asked for per client rather than
    /// fixed at composition — the shape a head takes when the answer can change
    /// while it runs, which is <see cref="SyncServiceEndpoint"/>'s: a URL saved
    /// on the Settings page reaches the next client the factory creates. The
    /// callback runs inside <c>IHttpClientFactory</c>'s configure step, so it
    /// must not throw; see that type for how it declines a bad value instead.
    /// </summary>
    public static IServiceCollection AddSyncClient(this IServiceCollection services, Func<IServiceProvider, Uri> baseAddress)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);

        // The token endpoint's own client, with no authentication handler on it.
        // See SyncTokenProvider for why it cannot be the same one. It does carry
        // the compatibility check: a token minted by a service this app is too old
        // for is a request that should not have gone out.
        services.AddHttpClient(SyncTokenProvider.HttpClientName, (sp, client) => client.BaseAddress = baseAddress(sp))
            .AddHttpMessageHandler<SyncCompatibilityHandler>();

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<SyncTokenProvider>();

        // One verdict for the process, so every client stops together, against
        // the version the head names (AddSyncAppVersion) or the entry assembly's.
        services.TryAddSingleton(_ => SyncAppVersion.OfEntryAssembly());
        services.TryAddSingleton<SyncCompatibility>();
        services.TryAddTransient<SyncCompatibilityHandler>();

        // One log for everything that replicates, registered with the client
        // both task and session sync sit on rather than with either of them:
        // the footer that reads it wants one list, in time order, of what moved
        // — not one per kind. Its logger and clock are optional parameters, so
        // a host that composes neither still gets a log that works.
        services.TryAddSingleton<SyncActivityLog>();
        services.TryAddTransient<SyncAuthenticationHandler>();

        // devices/register, devices/pair and devices/token are anonymous, and
        // devices/codes and devices/me are bearer — one client covers both,
        // because sending no Authorization header when this device has no token
        // is exactly what an unpaired device should do.
        services.AddHttpClient<DevicePairingClient>((sp, client) => client.BaseAddress = baseAddress(sp))
            .AddSyncPipeline();

        // The claude.ai connector's owner calls (local ADR 0058 §8), all bearer: the
        // Remote connector card resolves the port, and a host with no sync client none.
        services.AddHttpClient<RemoteConnectorClient>((sp, client) => client.BaseAddress = baseAddress(sp))
            .AddSyncPipeline();
        services.TryAddTransient<IRemoteConnector>(sp => sp.GetRequiredService<RemoteConnectorClient>());

        // The pairings the codes this device issues open. While a code waits, the device
        // list is read through the pairing client to see the device that redeemed it, and
        // the person is asked on this desktop whether to keep it; a notification about the
        // pairing closes when that is answered or the code expires unredeemed. One for the
        // process, because the pairing client is transient. Notifications and the client
        // are resolved when they are needed, not here: a host that composed no
        // notifications asks and closes nothing. What is asked and closed is the Notifications
        // context's (IPairingNotices, its AddNotificationsSync), and its answer handler and probe
        // ask back through IPairings, which the pairings answer (local ADR 0078, Q2).
        services.TryAddSingleton(sp => new PairingSubjects(
            sp.GetService<IPairingNotices>,
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<PairingSubjects>>(),
            sp.GetService<DevicePairingClient>));
        services.TryAddSingleton<IPairings>(sp => sp.GetRequiredService<PairingSubjects>());

        // Whether a device is one of the owner's paired devices now, read from the device
        // list: the notification exchange asks it before a reply from another device is
        // accepted, and the question relay again before an answer reaches a waiting agent.
        services.TryAddSingleton<IPairedDevices>(sp => new RosterPairedDevices(sp));

        return services;
    }

    /// <summary>
    /// The handlers every sync client carries, in order: the token, then the
    /// compatibility check, which holds the request while the service is newer
    /// than this app (<see cref="SyncCompatibilityHandler"/>). After the token so
    /// the check's own <c>GET /</c> goes out without one. Call it after
    /// <see cref="AddSyncClient"/>, which registers both handlers.
    /// </summary>
    public static IHttpClientBuilder AddSyncPipeline(this IHttpClientBuilder client)
    {
        ArgumentNullException.ThrowIfNull(client);

        return client
            .AddHttpMessageHandler<SyncAuthenticationHandler>()
            .AddHttpMessageHandler<SyncCompatibilityHandler>();
    }

    /// <summary>
    /// Names the version of the running app that the sync service's is compared
    /// with — the one the head's update window shows, its MSIX package or APK
    /// version. Replaces the entry-assembly default whether it is called before
    /// or after <see cref="AddSyncClient"/>.
    /// </summary>
    public static IServiceCollection AddSyncAppVersion(this IServiceCollection services, Func<IServiceProvider, string> version)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(version);

        services.RemoveAll<SyncAppVersion>();
        services.AddSingleton(sp => new SyncAppVersion(version(sp)));

        return services;
    }

    /// <summary>
    /// Adds task replication on top of <see cref="AddSyncClient"/>: the replica
    /// client, the merge, the session and the background loop that runs it. Call it after
    /// <see cref="AddSyncClient"/> and against the same address, whose token pipeline its typed
    /// client chains onto.
    /// <para>
    /// <strong>Opt-in, and only a host may opt in.</strong> It needs <see cref="ITaskReplication"/>
    /// (Work's <c>AddWorkSync</c>) and <see cref="ITaskSyncStateStore"/>, which the mobile heads lack.
    /// A separate call rather than a check, which would silently skip a host composing them later.
    /// </para>
    /// <para>
    /// <strong>A head has to start the loop.</strong> <see cref="TaskSyncWorker"/> is a singleton
    /// with a timer, not an <c>IHostedService</c>, so a head resolves it once after <c>Build()</c>.
    /// It gates on an <see cref="Backlog.SharedKernel.IAppFeatureSettings"/> and an <see cref="IDeviceCredentialStore"/>.
    /// </para>
    /// </summary>
    public static IServiceCollection AddTaskSyncClient(this IServiceCollection services, Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddTaskSyncClient(_ => baseAddress);
    }

    /// <summary>The per-client-address form of <see cref="AddTaskSyncClient(IServiceCollection, Uri)"/>;
    /// pass the same callback <see cref="AddSyncClient(IServiceCollection, Func{IServiceProvider, Uri})"/> got.</summary>
    public static IServiceCollection AddTaskSyncClient(this IServiceCollection services, Func<IServiceProvider, Uri> baseAddress)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);

        // Both halves of task replication are bearer, so this one always carries
        // the token. Its own typed client rather than the pairing client's: the
        // two have different retry and timeout profiles — this one's is the
        // replication pipeline, the pairing client's is still the host default —
        // and sharing one would mean choosing between them.
        services.AddHttpClient<TaskSyncClient>((sp, client) => client.BaseAddress = baseAddress(sp))
            .AddSyncPipeline()
            .WithReplicationPipeline();

        // Where a pulled capture's files come from (local ADR 0014). Here and
        // not in AddSyncClient because the intake that asks for them is part of
        // task replication — a capture arrives on the task feed — and a head
        // without that feed has no capture to fetch files for. Bearer, like the
        // feed, and transient over its typed client for the reason below. The
        // Inbox answers its own attachment source over it (AddInboxSync).
        services.AddHttpClient<SyncAttachmentDownloads>((sp, client) => client.BaseAddress = baseAddress(sp))
            .AddSyncPipeline();
        services.TryAddTransient<ISyncAttachmentDownloads>(sp => sp.GetRequiredService<SyncAttachmentDownloads>());

        // Transient rather than singleton, because both take the typed client
        // above and IHttpClientFactory owns its lifetime — a singleton here would
        // pin one handler chain for the life of the process. The state they share
        // is the host's ITaskSyncStateStore, which is where the singleton belongs.
        // The phone's requests a pull dealt with — impediment edits and attachment requests —
        // waiting for the push that retires them (local ADR 0035 §8, ADR 0050 §3). A
        // singleton: the merge that adds and the session that sends are transient, and must
        // meet in one queue. It takes the held-request store AddKnowledgeEventSyncStore
        // registers, where a head registered one.
        services.TryAddSingleton<PhoneRequestRetirements>();
        services.TryAddTransient<TaskFeedMerge>();
        services.TryAddTransient<TaskSyncSession>();

        // And a singleton, because the schedule is the thing it holds: a second
        // worker would be a second timer, and two timers are the overlapping
        // cycles its own guard exists to prevent. It takes the provider rather
        // than the session for the reason the two lines above are transient.
        services.TryAddSingleton<TaskSyncWorker>();

        // What an owner may ask of the loop (local ADR 0078, decision Q6): Work's roadmap
        // waits for its first pull before its first read (local ADR 0018), answering its own
        // IRoadmapCatchUp over this in AddWorkSync. Here because the loop is: a head without
        // task replication has no pull to wait for and registers none, and the roadmap reads
        // at once.
        services.TryAddSingleton<ITaskFeedTrigger>(sp => sp.GetRequiredService<TaskSyncWorker>());

        return services;
    }

    /// <summary>Where <see cref="AddSessionSyncStores"/> puts this device's
    /// session-replication progress inside the folder it is given.</summary>
    private const string SessionSyncStateFileName = "session-sync-state.json";

    /// <summary>
    /// The file session replication keeps its progress in, inside
    /// <paramref name="folderPath"/>; the Sessions adapters' <c>AddSessionsSync</c> keeps the
    /// pulled records beside it.
    /// <para>
    /// A file on every platform, for the reason <see cref="TaskSyncStateStoreFactory"/> gives.
    /// <c>TryAdd</c>, so a host or a test that has already chosen its own store keeps it.
    /// </para>
    /// </summary>
    /// <remarks>Decision: local ADR 0078</remarks>
    /// <param name="folderPath">A per-user, per-installation folder. Never the workspace root,
    /// which a file-sync product may carry to a device that would adopt this watermark.</param>
    public static IServiceCollection AddSessionSyncStores(this IServiceCollection services, string folderPath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        services.TryAddSingleton<ISessionSyncStateStore>(
            _ => new FileSessionSyncStateStore(Path.Combine(folderPath, SessionSyncStateFileName)));

        return services;
    }

    /// <summary>
    /// Adds session replication on top of <see cref="AddSyncClient"/>: the record
    /// client, the exchange, the loop that runs it, and the two ports the Sessions
    /// context reaches it through — <see cref="ISessionSyncTrigger"/> and
    /// <see cref="IThisDevice"/>. Call it after <see cref="AddSyncClient"/> and against the same
    /// address, whose token pipeline its typed client chains onto.
    /// <para>
    /// <strong>Opt-in, and only a head that has sessions may opt in.</strong> Separate from
    /// <see cref="AddTaskSyncClient"/> because a head can have tasks and no sessions; both loops
    /// answer to the one <c>sync</c> feature key.
    /// </para>
    /// <para>
    /// <strong>What a caller owes it:</strong> <see cref="ISessionReplication"/> (<c>AddSessionsSync</c>),
    /// an <see cref="ISessionSyncStateStore"/> (<see cref="AddSessionSyncStores"/>), an
    /// <see cref="Backlog.SharedKernel.IAppFeatureSettings"/> and an <see cref="IDeviceCredentialStore"/>.
    /// </para>
    /// <para>
    /// <strong>A head has to start the loop.</strong> <see cref="SessionSyncWorker"/> is a singleton
    /// with a timer, not an <c>IHostedService</c>, so a head resolves it once after <c>Build()</c>.
    /// </para>
    /// </summary>
    /// <remarks>Decision: local ADR 0078</remarks>
    public static IServiceCollection AddSessionSyncClient(this IServiceCollection services, Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddSessionSyncClient(_ => baseAddress);
    }

    /// <summary>The per-client-address form of <see cref="AddSessionSyncClient(IServiceCollection, Uri)"/>;
    /// pass the same callback <see cref="AddSyncClient(IServiceCollection, Func{IServiceProvider, Uri})"/> got.</summary>
    public static IServiceCollection AddSessionSyncClient(this IServiceCollection services, Func<IServiceProvider, Uri> baseAddress)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);

        // Both halves of session replication are bearer, so this one always
        // carries the token. Its own typed client rather than the task one's: they
        // have different batch sizes and different failure codes, so a client can
        // move to its own pipeline without the other. Today both carry the same
        // replication pipeline.
        services.AddHttpClient<SessionSyncClient>((sp, client) => client.BaseAddress = baseAddress(sp))
            .AddSyncPipeline()
            .WithReplicationPipeline();

        // Transient, because it takes the typed client above and
        // IHttpClientFactory owns its lifetime — a singleton here would pin one
        // handler chain for the life of the process. The state it shares with the
        // next cycle is the host's progress store and the Sessions context's
        // records, which is where the singletons belong.
        services.TryAddTransient<SessionSyncSession>();

        // And a singleton, because the schedule is the thing it holds: a second
        // worker would be a second timer, and two timers are the overlapping
        // cycles its own guard exists to prevent.
        services.TryAddSingleton<SessionSyncWorker>();

        // What the Sessions context may ask of the loop (local ADR 0078 §3): send every
        // record again once the pane's update button amended them. The Sessions adapters
        // answer ISessionRecordPublisher over it, so neither side sees the other.
        services.TryAddSingleton<ISessionSyncTrigger, SessionSyncTrigger>();

        // Which device id the service issued this one, so the Sessions context's
        // replicated sources can tell this machine's own records from the others'.
        services.TryAddSingleton<IThisDevice>(sp => new ThisDevice(sp.GetService<IDeviceCredentialStore>()));

        return services;
    }

    /// <summary>Where <see cref="AddAnnotationSyncStore"/> puts this device's
    /// annotation-replication progress inside the folder it is given.</summary>
    private const string AnnotationSyncStateFileName = "annotation-sync-state.json";

    /// <summary>
    /// The one file annotation replication keeps, inside <paramref name="folderPath"/>
    /// — the same per-user, per-installation folder the task and session
    /// progress files sit in, and never the workspace root, for the reason
    /// <see cref="AddSessionSyncStores"/> gives. One file rather than two because
    /// the records themselves live in the Devbook annotation store the host
    /// composes; only the progress is replication's own. <c>TryAdd</c>, so a
    /// host or a test that has already chosen its store keeps it.
    /// </summary>
    public static IServiceCollection AddAnnotationSyncStore(this IServiceCollection services, string folderPath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        services.TryAddSingleton<IAnnotationSyncStateStore>(
            _ => new FileAnnotationSyncStateStore(Path.Combine(folderPath, AnnotationSyncStateFileName)));

        return services;
    }

    /// <summary>
    /// Adds annotation replication on top of <see cref="AddSyncClient"/>: the
    /// replica client, the merge, the exchange and the loop that runs it.
    /// <para>
    /// Call it after <see cref="AddSyncClient"/> and against the same address. Opt-in: it takes an
    /// <see cref="IAnnotationReplication"/> (Devbook's <c>AddDevbookSync</c>) and an <see cref="IAnnotationSyncStateStore"/>
    /// (<see cref="AddAnnotationSyncStore"/>). A head resolves <see cref="AnnotationSyncWorker"/> once after <c>Build()</c>.
    /// </para>
    /// </summary>
    public static IServiceCollection AddAnnotationSyncClient(this IServiceCollection services, Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddAnnotationSyncClient(_ => baseAddress);
    }

    /// <summary>The per-client-address form of <see cref="AddAnnotationSyncClient(IServiceCollection, Uri)"/>;
    /// pass the same callback <see cref="AddSyncClient(IServiceCollection, Func{IServiceProvider, Uri})"/> got.</summary>
    public static IServiceCollection AddAnnotationSyncClient(this IServiceCollection services, Func<IServiceProvider, Uri> baseAddress)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);

        services.AddHttpClient<AnnotationSyncClient>((sp, client) => client.BaseAddress = baseAddress(sp))
            .AddSyncPipeline()
            .WithReplicationPipeline();

        // Transient over the typed client above, for the reason the task merge
        // and session are; the state they share is the host's store.
        services.TryAddTransient<AnnotationReplicaMerge>();
        services.TryAddTransient<AnnotationSyncSession>();

        services.TryAddSingleton<AnnotationSyncWorker>();

        return services;
    }

    /// <summary>Where <see cref="AddDevbookSubjectSyncStore"/> puts this device's
    /// devbook subject replication progress inside the folder it is given.</summary>
    private const string DevbookSubjectSyncStateFileName = "devbook-subject-sync-state.json";

    /// <summary>
    /// The one file devbook subject replication keeps, inside
    /// <paramref name="folderPath"/> — the per-installation folder the other feeds'
    /// progress sits in. One file, because the states themselves live in the
    /// Devbook subject state store the host composes. <c>TryAdd</c>, so a host or
    /// a test that chose its store keeps it.
    /// </summary>
    public static IServiceCollection AddDevbookSubjectSyncStore(this IServiceCollection services, string folderPath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        services.TryAddSingleton<IDevbookSubjectSyncStateStore>(
            _ => new FileDevbookSubjectSyncStateStore(Path.Combine(folderPath, DevbookSubjectSyncStateFileName)));

        return services;
    }

    /// <summary>
    /// Adds devbook subject replication on top of <see cref="AddSyncClient"/>: the
    /// replica client, the merge, the exchange and the loop that runs it.
    /// <para>
    /// Opt-in on <see cref="AddAnnotationSyncClient(IServiceCollection, Uri)"/>'s terms: it takes an
    /// <see cref="IDevbookSubjectReplication"/> (<c>AddDevbookSync</c>) and an <see cref="IDevbookSubjectSyncStateStore"/>
    /// (<see cref="AddDevbookSubjectSyncStore"/>). A head resolves <see cref="DevbookSubjectSyncWorker"/> once after <c>Build()</c>.
    /// </para>
    /// </summary>
    public static IServiceCollection AddDevbookSubjectSyncClient(this IServiceCollection services, Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddDevbookSubjectSyncClient(_ => baseAddress);
    }

    /// <summary>The per-client-address form of <see cref="AddDevbookSubjectSyncClient(IServiceCollection, Uri)"/>;
    /// pass the same callback <see cref="AddSyncClient(IServiceCollection, Func{IServiceProvider, Uri})"/> got.</summary>
    public static IServiceCollection AddDevbookSubjectSyncClient(this IServiceCollection services, Func<IServiceProvider, Uri> baseAddress)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);

        services.AddHttpClient<DevbookSubjectSyncClient>((sp, client) => client.BaseAddress = baseAddress(sp))
            .AddSyncPipeline()
            .WithReplicationPipeline();

        services.TryAddTransient<DevbookSubjectReplicaMerge>();
        services.TryAddTransient<DevbookSubjectSyncSession>();

        services.TryAddSingleton<DevbookSubjectSyncWorker>();

        return services;
    }

    /// <summary>Where <see cref="AddFactoryConfigurationSyncStore"/> puts this device's
    /// factory configuration replication progress inside the folder it is given.</summary>
    private const string FactoryConfigurationSyncStateFileName = "factory-configuration-sync-state.json";

    /// <summary>
    /// The one file factory configuration replication keeps (local ADR 0081 §1), inside
    /// <paramref name="folderPath"/> — the per-installation folder the other feeds' progress
    /// sits in. One file, because the configurations themselves live in the Factory store the
    /// host composes. <c>TryAdd</c>, so a host or a test that chose its store keeps it.
    /// </summary>
    public static IServiceCollection AddFactoryConfigurationSyncStore(this IServiceCollection services, string folderPath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        services.TryAddSingleton<IFactoryConfigurationSyncStateStore>(
            _ => new FileFactoryConfigurationSyncStateStore(Path.Combine(folderPath, FactoryConfigurationSyncStateFileName)));

        return services;
    }

    /// <summary>
    /// Adds factory configuration replication (local ADR 0081 §1) on top of
    /// <see cref="AddSyncClient"/>: the replica client, the merge, the exchange and the loop
    /// that runs it.
    /// <para>
    /// Opt-in: it takes an <see cref="IFactoryConfigurationReplication"/> (the Factory adapters) and an
    /// <see cref="IFactoryConfigurationSyncStateStore"/> (<see cref="AddFactoryConfigurationSyncStore"/>).
    /// A head resolves <see cref="FactoryConfigurationSyncWorker"/> once after <c>Build()</c>.
    /// </para>
    /// </summary>
    public static IServiceCollection AddFactoryConfigurationSyncClient(this IServiceCollection services, Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddFactoryConfigurationSyncClient(_ => baseAddress);
    }

    /// <summary>The per-client-address form of <see cref="AddFactoryConfigurationSyncClient(IServiceCollection, Uri)"/>;
    /// pass the same callback <see cref="AddSyncClient(IServiceCollection, Func{IServiceProvider, Uri})"/> got.</summary>
    public static IServiceCollection AddFactoryConfigurationSyncClient(this IServiceCollection services, Func<IServiceProvider, Uri> baseAddress)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);

        services.AddHttpClient<FactoryConfigurationSyncClient>((sp, client) => client.BaseAddress = baseAddress(sp))
            .AddSyncPipeline()
            .WithReplicationPipeline();

        services.TryAddTransient<FactoryConfigurationReplicaMerge>();
        services.TryAddTransient<FactoryConfigurationSyncSession>();

        services.TryAddSingleton<FactoryConfigurationSyncWorker>();

        return services;
    }

    /// <summary>Where <see cref="AddKnowledgeEventSyncStore"/> puts this device's knowledge
    /// event replication progress inside the folder it is given.</summary>
    private const string KnowledgeEventSyncStateFileName = "knowledge-event-sync-state.json";

    /// <summary>Where <see cref="AddKnowledgeEventSyncStore"/> keeps the phone's attachment
    /// requests this desktop could not answer yet.</summary>
    private const string HeldAttachmentRequestsFileName = "held-attachment-requests.json";

    /// <summary>
    /// The two files knowledge event replication keeps, inside <paramref name="folderPath"/> —
    /// the per-installation folder the other feeds' progress sits in: the feed's progress, and
    /// the phone's attachment requests held until this desktop can answer them. The events
    /// themselves live in the Events tables the host composes. <c>TryAdd</c>, so a host or a
    /// test that chose its store keeps it.
    /// </summary>
    public static IServiceCollection AddKnowledgeEventSyncStore(this IServiceCollection services, string folderPath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        services.TryAddSingleton<IKnowledgeEventSyncStateStore>(
            _ => new FileKnowledgeEventSyncStateStore(Path.Combine(folderPath, KnowledgeEventSyncStateFileName)));
        services.TryAddSingleton<IHeldAttachmentRequestStore>(sp => new FileHeldAttachmentRequestStore(
            Path.Combine(folderPath, HeldAttachmentRequestsFileName),
            sp.GetService<ILogger<FileHeldAttachmentRequestStore>>()));

        return services;
    }

    /// <summary>
    /// Adds knowledge event replication (local ADR 0050 §2) on top of <see cref="AddSyncClient"/>:
    /// the replica client, the merge, the exchange and the loop that runs it.
    /// <para>
    /// Opt-in: it takes the <see cref="IEventReplication"/> Events answers (<c>AddEventsSync()</c>,
    /// local ADR 0078) and an <see cref="IKnowledgeEventSyncStateStore"/> (<see cref="AddKnowledgeEventSyncStore"/>).
    /// A head resolves <see cref="KnowledgeEventSyncWorker"/> once after <c>Build()</c>.
    /// </para>
    /// </summary>
    public static IServiceCollection AddKnowledgeEventSyncClient(this IServiceCollection services, Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddKnowledgeEventSyncClient(_ => baseAddress);
    }

    /// <summary>The per-client-address form of <see cref="AddKnowledgeEventSyncClient(IServiceCollection, Uri)"/>;
    /// pass the same callback <see cref="AddSyncClient(IServiceCollection, Func{IServiceProvider, Uri})"/> got.</summary>
    public static IServiceCollection AddKnowledgeEventSyncClient(this IServiceCollection services, Func<IServiceProvider, Uri> baseAddress)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);

        services.AddHttpClient<KnowledgeEventSyncClient>((sp, client) => client.BaseAddress = baseAddress(sp))
            .AddSyncPipeline()
            .WithReplicationPipeline();

        services.TryAddTransient<KnowledgeEventReplicaMerge>();
        services.TryAddTransient<KnowledgeEventSyncSession>();

        services.TryAddSingleton<KnowledgeEventSyncWorker>();

        return services;
    }

    /// <summary>Where <see cref="AddNotificationSyncStore"/> puts this device's
    /// notification-exchange progress inside the folder it is given.</summary>
    private const string NotificationSyncStateFileName = "notification-sync-state.json";

    /// <summary>
    /// The one file the notification exchange keeps, inside <paramref name="folderPath"/> —
    /// the per-installation folder the other feeds' progress sits in. <c>TryAdd</c>, so a host
    /// or a test that chose its store keeps it.
    /// </summary>
    public static IServiceCollection AddNotificationSyncStore(this IServiceCollection services, string folderPath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        services.TryAddSingleton<INotificationSyncStateStore>(
            _ => new FileNotificationSyncStateStore(Path.Combine(folderPath, NotificationSyncStateFileName)));

        return services;
    }

    /// <summary>
    /// Adds the notification exchange (local ADR 0039) on top of <see cref="AddSyncClient"/>:
    /// the client, the exchange and the two-minute loop that runs it on an owner desktop.
    /// <para>
    /// Opt-in: it takes <see cref="INotificationReplication"/> (<c>AddNotificationsSync()</c> on an
    /// owner head, local ADR 0078) and an <see cref="INotificationSyncStateStore"/> (<see cref="AddNotificationSyncStore"/>).
    /// A head resolves <see cref="NotificationSyncWorker"/> and <see cref="NotificationNudgeListener"/> once after <c>Build()</c>.
    /// </para>
    /// </summary>
    public static IServiceCollection AddNotificationSyncClient(this IServiceCollection services, Func<IServiceProvider, Uri> baseAddress)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(baseAddress);

        services.AddHttpClient<NotificationSyncClient>((sp, client) => client.BaseAddress = baseAddress(sp))
            .AddSyncPipeline()
            .WithReplicationPipeline();

        // The exchange takes IPairedDevices from AddSyncClient and the head's IMcpAuditLog when
        // they are composed, so a reply from a device not paired now is rejected and audited
        // before it is accepted (ADR 0058, Phase 2); without them it takes every reply.
        services.TryAddTransient<NotificationSyncSession>();
        services.TryAddSingleton<NotificationSyncWorker>();

        // The realtime nudge (local ADR 0039 §4): the listener holds the Web PubSub socket and
        // drives the worker above. Like the worker it is a singleton the head resolves once;
        // against a sync service with no hub it asks, hears there is none, and the worker's
        // two-minute poll carries on alone.
        services.TryAddSingleton<INotificationNudgeTarget>(sp => sp.GetRequiredService<NotificationSyncWorker>());
        services.TryAddSingleton<INotificationNudgeSocketConnector, ClientWebSocketNudgeConnector>();
        services.TryAddSingleton<NotificationNudgeListener>();

        return services;
    }

    /// <summary>How long one replication attempt is waited for: the hundred
    /// seconds a plain <see cref="HttpClient"/> allows, sized for a full batch
    /// against a cold replica rather than for the typical call.</summary>
    internal static readonly TimeSpan ReplicationAttemptBudget = TimeSpan.FromSeconds(100);

    /// <summary>How long one replication call is waited for across its retries.
    /// Only pulls retry, so a push never sees more than one
    /// <see cref="ReplicationAttemptBudget"/>.</summary>
    internal static readonly TimeSpan ReplicationTotalBudget = TimeSpan.FromMinutes(5);

    /// <summary>How far past <see cref="ReplicationTotalBudget"/> a replication
    /// client's own <see cref="HttpClient.Timeout"/> sits: room for the token
    /// fetch in front of the pipeline, so the pipeline's total is what ends a slow
    /// call and the client's timeout only bounds what the pipeline cannot.</summary>
    internal static readonly TimeSpan ReplicationClientMargin = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Takes the host's default pipeline off a replication client and puts its own
    /// on.
    /// <para>
    /// The host default retries every method at ten seconds an attempt; a resent push that had
    /// landed is refused item by item, so the session reports as refused what the service kept.
    /// Guideline ADR 0015: never retry a non-idempotent command.
    /// </para>
    /// </summary>
    private static IHttpClientBuilder WithReplicationPipeline(this IHttpClientBuilder client)
    {
        // The experimental attribute on RemoveAllResilienceHandlers is a warning
        // about the API's shape, not its behaviour; it is the one published way
        // to take the host's default pipeline off a client.
#pragma warning disable EXTEXP0001
        client.RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001

        client.AddStandardResilienceHandler(ConfigureReplicationPipeline);

        // HttpClient.Timeout wraps the whole chain, the token fetch in
        // SyncAuthenticationHandler included. The resilience handler leaves it
        // infinite so the pipeline's total is the budget; this puts a finite
        // outer bound back (guideline ADR 0015: no infinite timeouts), past the
        // pipeline's total so it never clips it. After the handler, so it is the
        // setting that stands.
        client.ConfigureHttpClient(http => http.Timeout = ReplicationTotalBudget + ReplicationClientMargin);

        return client;
    }

    /// <summary>The options <see cref="WithReplicationPipeline"/> applies, apart
    /// so a test can hold the pipeline to them without composing a host.</summary>
    internal static void ConfigureReplicationPipeline(HttpStandardResilienceOptions options)
    {
        // The push goes out once; the pull is a read and still retries.
        options.Retry.DisableForUnsafeHttpMethods();
        options.AttemptTimeout.Timeout = ReplicationAttemptBudget;
        options.TotalRequestTimeout.Timeout = ReplicationTotalBudget;
        // The circuit breaker must sample over at least twice the attempt or the
        // options fail validation. Its minimum throughput is a hundred calls,
        // which one device's sync loop does not reach in that window, so the
        // window is set for the validator, not the breaker.
        options.CircuitBreaker.SamplingDuration = ReplicationAttemptBudget * 2;
    }
}
