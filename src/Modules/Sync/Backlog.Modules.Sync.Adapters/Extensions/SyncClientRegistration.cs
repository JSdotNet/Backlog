using Backlog.Modules.Sync.Adapters.Annotations;
using Backlog.Modules.Sync.Adapters.DevbookSubjects;
using Backlog.Modules.Sync.Adapters.FactoryConfigurations;
using Backlog.Modules.Sync.Adapters.KnowledgeEvents;
using Backlog.Modules.Sync.Adapters.Notifications;
using Backlog.Modules.Sync.Adapters.Sessions;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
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
    /// <paramref name="baseAddress"/> — the surface every head can compose,
    /// whatever else it does or does not have.
    /// <para>
    /// Task replication is not here. It is
    /// <see cref="AddTaskSyncClient(IServiceCollection, Uri)"/>, because it needs
    /// an <see cref="ITaskReplication"/> and the mobile
    /// heads have none: registering it for every caller took both of them down
    /// inside <c>Build()</c>, on a provider validation neither the build nor the
    /// unit suite can see.
    /// </para>
    /// <para>
    /// It deliberately does not register an <see cref="IDeviceCredentialStore"/>
    /// or an <see cref="ITaskSyncStateStore"/>. Which store is right is the one
    /// thing only the host knows — DPAPI on the Windows desktop, its own file
    /// under the content root in each browser harness so the two are two distinct
    /// devices, and in memory on the Android head until its secure-storage
    /// adapter lands. Registering a default here would make the wrong one
    /// silently work, and for the sync state that failure is invisible: two
    /// harnesses sharing one watermark would each skip what the other had
    /// pushed, with nothing failing to say so.
    /// </para>
    /// <para>
    /// A host with data clients of its own — mobile's <c>CloudSyncClient</c> —
    /// chains <see cref="AddSyncPipeline"/> onto them so they leave carrying the
    /// same token and stop with the rest when the service is newer than the app.
    /// The handlers are transient because <c>IHttpClientFactory</c> owns handler
    /// lifetimes; the provider and the compatibility verdict behind them are the
    /// singletons that hold the state.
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
        // notifications asks and closes nothing.
        services.TryAddSingleton(sp => new PairingSubjects(
            sp.GetService<INotifications>,
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<PairingSubjects>>(),
            sp.GetService<DevicePairingClient>));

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
    /// client, the merge, the session and the background loop that runs it.
    /// <para>
    /// Call it after <see cref="AddSyncClient"/> and against the same address —
    /// the typed client here chains onto the token pipeline that call registers,
    /// and on its own it would leave every replication request anonymous.
    /// </para>
    /// <para>
    /// <strong>Opt-in, and only a host may opt in.</strong> All three take
    /// <see cref="ITaskReplication"/> (Work's <c>AddWorkSync</c>) and the session also
    /// takes <see cref="ITaskSyncStateStore"/>, and a head that has neither is
    /// not a head that forgot them: the mobile heads carry the Inbox and no local
    /// task database at all. Registering these for every caller is what took both
    /// of them down at <c>Build()</c>.
    /// </para>
    /// <para>
    /// It is a separate call rather than a check inside
    /// <see cref="AddSyncClient"/> for whether the collection already holds a
    /// repository. That check would read as safer and be worse: a host that
    /// composes its repository <em>after</em> its sync client — which is a matter
    /// of line order, not of intent — would get no task sync, no session, and
    /// nothing at all to say so. A missing call is visible in the host's own
    /// composition; a sync client that silently declined to sync is visible
    /// nowhere.
    /// </para>
    /// <para>
    /// <strong>The loop is part of replication, and a head has to start it.</strong>
    /// <see cref="TaskSyncWorker"/> is registered here because a device that only
    /// replicates when somebody opens Settings and presses a button is not
    /// replicating. It is a singleton with a timer inside it rather than an
    /// <c>IHostedService</c> — see that type for why the MAUI head leaves no
    /// place for one — which means nothing starts it except the first resolve.
    /// A head that calls this must therefore ask for it once after
    /// <c>Build()</c>: a singleton nobody resolves is a singleton that never
    /// runs, and there is nothing about that failure to notice.
    /// </para>
    /// <para>
    /// The loop also adds one thing to what a caller owes this method: an
    /// <see cref="Backlog.SharedKernel.IAppFeatureSettings"/>, on top of the
    /// <see cref="ITaskSyncStateStore"/> and <see cref="IDeviceCredentialStore"/>
    /// the session and the token pipeline already need. It gates on the
    /// <c>task-sync</c> feature and on this device being paired, because a person
    /// can have paired devices and still not want their tasks leaving the
    /// machine, and an unpaired device has no owner to replicate under. A head
    /// that leaves the feature store out fails provider validation rather than
    /// silently syncing whatever the person switched off.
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
        // feed, and transient over its typed client for the reason below.
        services.AddHttpClient<InboxAttachmentSyncSource>((sp, client) => client.BaseAddress = baseAddress(sp))
            .AddSyncPipeline();
        services.TryAddTransient<IInboxAttachmentSource>(sp => sp.GetRequiredService<InboxAttachmentSyncSource>());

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

        // The roadmap's first read waits for this loop's first pull (local ADR 0018).
        // Here because the loop is: a head without task replication has no pull to
        // wait for and registers none, and the roadmap reads at once. The replication
        // port the merge and the session take is Work's plan port, registered by
        // AddRoadmapModule, and both take it as optional.
        services.TryAddSingleton<IRoadmapCatchUp, TaskSyncRoadmapCatchUp>();

        return services;
    }

    /// <summary>
    /// The key the replicated session source is registered under.
    /// <para>
    /// Its value never has to agree with anything: the composite that merges the
    /// sources asks for <c>KeyedService.AnyKey</c>, so every contributor is
    /// collected whatever it called itself and the two projects need share no
    /// constant. What the key <em>does</em> is keep this registration out of the
    /// unkeyed <see cref="IAgentSessionSource"/> slot the composite occupies —
    /// two unkeyed registrations would make the last one win and one of the two
    /// halves of the list vanish silently, and a composite that enumerated the
    /// unkeyed registrations would enumerate itself.
    /// </para>
    /// </summary>
    private const string ReplicatedSessionSourceKey = "sync.replicated";

    /// <summary>The key the replicated activity source is registered under, on
    /// the same terms as <see cref="ReplicatedSessionSourceKey"/>: its own slot
    /// beside the unkeyed <see cref="IAgentActivitySource"/> the composite
    /// occupies, and a value nothing else has to agree with.</summary>
    private const string ReplicatedActivitySourceKey = "sync.replicated-activity";

    /// <summary>Where <see cref="AddSessionSyncStores"/> puts this device's
    /// session-replication progress inside the folder it is given.</summary>
    private const string SessionSyncStateFileName = "session-sync-state.json";

    /// <summary>Where <see cref="AddSessionSyncStores"/> puts the records pulled
    /// from the owner's feed.</summary>
    private const string ReplicatedSessionsFileName = "replicated-sessions.json";

    /// <summary>
    /// The two files session replication keeps, both inside
    /// <paramref name="folderPath"/>.
    /// <para>
    /// Two stores and one call. They are separate stores because one file
    /// carrying both would make the exchanges fail together — see
    /// <see cref="ISessionSyncStateStore"/> — and one call because the thing only
    /// the host knows is <em>where</em>, not how many files that turns into. A
    /// host naming one folder cannot put half of this in the right place and half
    /// somewhere else.
    /// </para>
    /// <para>
    /// A file on every platform and no branch, for the reason
    /// <see cref="TaskSyncStateStoreFactory"/> gives: nothing here is a secret, so
    /// there is no DPAPI decision to take, and a store that forgot its progress
    /// when the process ended would re-push the whole machine on every run — and
    /// lose every record the cursor had already moved past.
    /// </para>
    /// <para>
    /// <c>TryAdd</c>, so a host or a test that has already chosen its own stores
    /// keeps them.
    /// </para>
    /// </summary>
    /// <param name="folderPath">A per-user, per-installation folder. Never the
    /// workspace root: that root can be pointed at a folder a file-sync product
    /// carries, and one device adopting another's session watermark would make it
    /// skip its own unpushed records with nothing on screen to say so.</param>
    public static IServiceCollection AddSessionSyncStores(this IServiceCollection services, string folderPath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        services.TryAddSingleton<ISessionSyncStateStore>(
            _ => new FileSessionSyncStateStore(Path.Combine(folderPath, SessionSyncStateFileName)));
        // The store measures its retention against a clock; a host that composed no
        // other clock gets the system one, and one that did keeps its own.
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IReplicatedSessionStore>(
            provider => new FileReplicatedSessionStore(
                Path.Combine(folderPath, ReplicatedSessionsFileName),
                provider.GetRequiredService<TimeProvider>()));

        return services;
    }

    /// <summary>
    /// Adds session replication on top of <see cref="AddSyncClient"/>: the record
    /// client, the alias lookup, the exchange, the source that answers with what
    /// other environments reported, and the loop that runs it.
    /// <para>
    /// Call it after <see cref="AddSyncClient"/> and against the same address —
    /// the typed client here chains onto the token pipeline that call registers,
    /// and on its own it would leave every session request anonymous, which the
    /// service answers 401 to.
    /// </para>
    /// <para>
    /// <strong>Opt-in, and only a head that has sessions may opt in.</strong> It
    /// is a separate call from <see cref="AddTaskSyncClient"/> and not a part of
    /// it, because the two answer different questions: a head can have a task
    /// database and no session readers, and the mobile heads have neither. Both
    /// loops answer to the one <c>sync</c> feature key: the split in composition
    /// is about what a head has, not about what a person wants replicated.
    /// </para>
    /// <para>
    /// <strong>What a caller owes it.</strong> An
    /// <see cref="IAgentSessionSource"/> — <c>AddAgentSessionSource()</c> — because
    /// the push reads this machine's sessions through the same port every screen
    /// does and filters to the local ones. An
    /// <see cref="ISessionSyncStateStore"/> and an
    /// <see cref="IReplicatedSessionStore"/>, which
    /// <see cref="AddSessionSyncStores"/> supplies. An
    /// <see cref="Backlog.SharedKernel.IAppFeatureSettings"/> and an
    /// <see cref="IDeviceCredentialStore"/>, which the loop reads as its two
    /// gates. A head missing any of them fails provider validation rather than
    /// silently syncing nothing, which is the failure
    /// <c>SyncClientRegistrationTests</c> exists to keep visible.
    /// </para>
    /// <para>
    /// <see cref="IRepositoryDirectory"/> is deliberately <em>not</em> on that
    /// list. It is asked for with <c>GetService</c> and its absence is an ordinary
    /// arrangement: a head that has not composed Work's adapters is a head where no
    /// repository has an alias yet, and a session record then carries the
    /// <c>owner/name</c> the agent recorded — which is true, where an exception at
    /// startup would only be inconvenient.
    /// </para>
    /// <para>
    /// <strong>The loop is part of replication, and a head has to start it.</strong>
    /// <see cref="SessionSyncWorker"/> is a singleton with a timer inside it rather
    /// than an <c>IHostedService</c>, so nothing starts it except the first
    /// resolve. A head that calls this must ask for it once after <c>Build()</c>:
    /// a singleton nobody resolves is a singleton that never runs, and there is
    /// nothing about that failure to notice.
    /// </para>
    /// </summary>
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

        // Optional by construction. GetService rather than GetRequiredService is
        // the whole of the arrangement described above: no directory means no
        // aliases, and no aliases means the recorded owner/name travels.
        services.TryAddSingleton<ISessionRepositoryAliases>(
            sp => new RepositoryDirectorySessionAliases(sp.GetService<IRepositoryDirectory>()));

        // Transient, because it takes the typed client above and
        // IHttpClientFactory owns its lifetime — a singleton here would pin one
        // handler chain for the life of the process. The state it shares with the
        // next cycle is the host's two stores, which is where the singletons
        // belong.
        //
        // Its IAgentActivitySource is an optional constructor parameter, which the
        // container fills from the unkeyed registration when a host made one —
        // AddAgentActivitySource()'s composite — and leaves null when it did not,
        // so a head without transcripts still pushes its records. The composite
        // is acceptable there even though it also answers with what other machines
        // reported: the push filters activity on Origin == Local, the same rule it
        // applies to the sessions themselves, so a record that arrived over the
        // wire never goes back out under this machine's id. Injecting the local
        // reader alone would need a key shared between two projects that
        // deliberately share none.
        services.TryAddTransient<SessionSyncSession>();

        // The read side, contributed to the merged source rather than registered
        // as the source. See ReplicatedSessionSourceKey for why it is keyed at
        // all; the composite that collects it is AddAgentSessionSource()'s, and
        // the two calls may be made in either order because both resolve lazily.
        services.TryAddKeyedSingleton<IAgentSessionSource, ReplicatedAgentSessionSource>(ReplicatedSessionSourceKey);

        // And its twin for the activity port, on identical terms: keyed, so it
        // contributes to AddAgentActivitySource()'s composite rather than
        // replacing the local reader, and Insights' adapter sees the other
        // machines' runs and waits without a line of its own.
        services.TryAddKeyedSingleton<IAgentActivitySource, ReplicatedAgentActivitySource>(ReplicatedActivitySourceKey);

        // And a singleton, because the schedule is the thing it holds: a second
        // worker would be a second timer, and two timers are the overlapping
        // cycles its own guard exists to prevent.
        services.TryAddSingleton<SessionSyncWorker>();

        // What the Sessions pane's update button asks once this machine's records are
        // amended: send them all again. Contributed only where sync is composed, so the
        // records themselves never depend on it.
        services.TryAddSingleton<ISessionRecordPublisher, SessionSyncRecordPublisher>();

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
    /// Call it after <see cref="AddSyncClient"/> and against the same address.
    /// Opt-in for the reason the other two are: it takes an
    /// <see cref="IAnnotationReplication"/>, which Devbook's <c>AddDevbookSync</c>
    /// composes over the desktop's annotation store, and an <see cref="IAnnotationSyncStateStore"/>, which
    /// <see cref="AddAnnotationSyncStore"/> supplies; a head with neither is not
    /// a head that forgot them. The loop is a singleton with a timer inside it,
    /// so a head that calls this must resolve <see cref="AnnotationSyncWorker"/>
    /// once after <c>Build()</c> or nothing ever runs.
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
    /// Opt-in on <see cref="AddAnnotationSyncClient(IServiceCollection, Uri)"/>'s
    /// terms: it takes an <see cref="IDevbookSubjectReplication"/>, which Devbook's
    /// <c>AddDevbookSync</c> composes over the desktop's subject state store, and an <see cref="IDevbookSubjectSyncStateStore"/>,
    /// which <see cref="AddDevbookSubjectSyncStore"/> supplies. The loop is a
    /// singleton with a timer inside it, so a head that calls this resolves
    /// <see cref="DevbookSubjectSyncWorker"/> once after <c>Build()</c>.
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
    /// The one file factory configuration replication keeps (local ADR 0079 §1), inside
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
    /// Adds factory configuration replication (local ADR 0079 §1) on top of
    /// <see cref="AddSyncClient"/>: the replica client, the merge, the exchange and the loop
    /// that runs it.
    /// <para>
    /// Opt-in on <see cref="AddDevbookSubjectSyncClient(IServiceCollection, Uri)"/>'s terms:
    /// it takes an <see cref="IFactoryConfigurationReplication"/>, which the Factory module's
    /// adapters compose over the desktop's Factory store, and an
    /// <see cref="IFactoryConfigurationSyncStateStore"/>, which
    /// <see cref="AddFactoryConfigurationSyncStore"/> supplies. The loop is a singleton with a
    /// timer inside it, so a head that calls this resolves
    /// <see cref="FactoryConfigurationSyncWorker"/> once after <c>Build()</c>.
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
    /// Opt-in on <see cref="AddDevbookSubjectSyncClient(IServiceCollection, Uri)"/>'s terms: it
    /// takes Events' <c>IKnowledgeEventReplication</c>, which a head composes with
    /// <c>AddEventsModule()</c>, and an <see cref="IKnowledgeEventSyncStateStore"/> from
    /// <see cref="AddKnowledgeEventSyncStore"/>. The loop is a singleton with a timer inside it,
    /// so a head that calls this resolves <see cref="KnowledgeEventSyncWorker"/> once after
    /// <c>Build()</c>.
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
    /// Opt-in like the other feeds: the exchange takes the Notifications module's
    /// <c>INotificationReplication</c> and <c>INotificationReplies</c>, which an owner head
    /// composes with <c>AddNotificationsModule()</c>, and an <see cref="INotificationSyncStateStore"/>
    /// from <see cref="AddNotificationSyncStore"/>. The loop is a singleton with a timer inside
    /// it, so a head that calls this resolves <see cref="NotificationSyncWorker"/> once after
    /// <c>Build()</c> — and <see cref="NotificationNudgeListener"/>, the realtime nudge's socket,
    /// the same way.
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

        // The owner's centre draws a question's screenshots from the files the exchange
        // uploads (local ADR 0039 §7), through the same reader.
        services.TryAddSingleton<INotificationImageFiles, NotificationImageFiles>();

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
    /// The host's <c>AddServiceDefaults()</c> puts the standard resilience pipeline
    /// on every client with defaults meant for a service talking to a service:
    /// retries for every method, ten seconds an attempt, thirty in all. Neither
    /// half fits a push. A push that runs past ten seconds is cancelled and sent
    /// again, and a 503 on one does not say the batch did not land. A second send
    /// of a batch that landed reaches a replica already holding every item, which
    /// refuses each as not later and answers an accepted count short of what
    /// landed, so the session reports as refused what the service kept. Guideline
    /// ADR 0015: never retry a non-idempotent command.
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
