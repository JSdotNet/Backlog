using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sessions.Adapters;

/// <summary>
/// Wires the adapters that answer <see cref="IAgentSessionSource"/> and, beside it,
/// <see cref="IDeliveryRunSource"/>.
/// </summary>
/// <remarks>
/// <para>
/// An extension method rather than a public adapter, for the reason Insights'
/// registration gives: composition is the host's decision, and keeping the types
/// internal means the pane cannot reach past its own port to the readers behind it.
/// A test replaces this call rather than having to unpick it.
/// </para>
/// <para>
/// Both hosts call it, and both get the same adapters — unlike
/// <c>IDevToolService</c>, where the desktop's adapter shells out to the CLIs and
/// the harness configures the same adapter to read the JSON only. There is nothing to differ about here: the sessions
/// are files in the profile of whoever is signed in, and the harness runs as the same
/// person on the same machine, so a "local development" variant would be the same
/// code reading the same folders.
/// </para>
/// <para>
/// Singletons, and two of the readers behind them keep a memory that one instance is
/// what makes worth keeping. The Claude session reader remembers what each transcript
/// was found to say, keyed on its length and write time, and — for the few written in
/// the last day — where its read stopped, so a refresh still walks every folder and
/// reads every live file but opens only the transcripts that moved, and reads only what
/// was appended to them. The delivery-run reader remembers what each run file was read
/// as, on the same key, and parses only the files that moved. There are two of those:
/// <see cref="LocalDeliveryRunSource"/> and <see cref="LocalDeliverySurfaceLifecycle"/>
/// each build their own over the same folders, so each keeps its own memory — the
/// pane's, and the one the lifecycle's run tools read through — and a parsed run is held
/// once per reader that has read it. Nothing else is held — no
/// handle, nothing per-surface — and every call still walks the folders again, which is
/// what makes the pane's refresh mean anything. Both memories are safe to share: a read
/// only ever replaces an entry with the same file read again, and a read that loses a
/// race to another repeats work rather than spoiling it.
/// </para>
/// <para>
/// A host must register <see cref="IDeviceIdentitySource"/> before calling this. The
/// local adapter stamps every session it reads with this device's id, and the identity is
/// the kernel's answer rather than this context's, because a machine name is not an
/// identity and three contexts need the same answer to that.
/// </para>
/// <para>
/// The Ask AI source over the same catalog is not here: it is the screen project's,
/// and a host composes it with <c>AddSessionsAiContentSource()</c> beside this call.
/// </para>
/// </remarks>
public static class SessionsAdapterRegistration
{
    /// <summary>
    /// The key the local reader is registered under.
    /// <para>
    /// The composite never has to agree with its value — it collects
    /// <c>KeyedService.AnyKey</c> — so a second contributor in another project picks
    /// its own. What the key does is keep this registration out of the unkeyed slot
    /// the composite occupies, which is what stops the two from overwriting one
    /// another and what stops the composite enumerating itself.
    /// </para>
    /// <para>
    /// Public for a host that needs this machine's sessions without the decorators on
    /// the unkeyed port, which read the question relay: the relay's own lookup.
    /// </para>
    /// </summary>
    public const string LocalSourceKey = "sessions.local";

    /// <summary>The key the local activity reader is registered under, on the
    /// same terms as <see cref="LocalSourceKey"/> and for the second port.</summary>
    private const string LocalActivitySourceKey = "activity.local";

    /// <summary>The keys this machine's session records contribute under — to the
    /// session composite and to the activity composite — so a session whose files are
    /// gone is still answered. Optional on the store: a host that composed none
    /// contributes nothing.</summary>
    private const string RecordedSourceKey = "sessions.recorded";

    /// <inheritdoc cref="RecordedSourceKey"/>
    private const string RecordedActivitySourceKey = "activity.recorded";

    /// <summary>
    /// This machine's own session readers, the merged source every consumer asks
    /// for, and the reader of the delivery runs the pane shows against them.
    /// <para>
    /// <strong>The unkeyed registration is a composite from the first day rather
    /// than from the day a second source appeared</strong>, and that is the part
    /// worth arguing. A host that composes only this call gets a composite of one,
    /// which behaves exactly as the local reader did; a host that also composes
    /// session replication gets a composite of two, without either call knowing
    /// about the other and without the order of the two lines mattering — every
    /// part is resolved lazily. The alternative, decorating whatever
    /// <see cref="IAgentSessionSource"/> was registered first, would have made the
    /// merged list depend on which line a host happened to write first, and the
    /// failure mode of getting it wrong is a pane that quietly shows half the
    /// sessions.
    /// </para>
    /// <para>
    /// Both consumers get the merge for free: <c>SessionsPane</c> injects the port,
    /// and Insights reaches the same registration through
    /// <c>AgentSessionAssistantSessionSource</c>. Neither learns that there is more
    /// than one place a session can come from.
    /// </para>
    /// </summary>
    public static IServiceCollection AddAgentSessionSource(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // GetService for the cache, as AddAgentActivitySource does and for the same
        // reason: a host that composed none still gets the right list, slower.
        // ISessionRepositoryResolver is the host's to supply, beside the transcript
        // facts cache: it reads the registered repositories, which live behind an
        // adapter this module may not reference (ModuleBoundaryTests). Optional for
        // the same reason the cache is — a head without a repository list places
        // no session anywhere, which is the true answer there.
        services.AddKeyedSingleton<IAgentSessionSource>(
            LocalSourceKey,
            (sp, _) => new LocalAgentSessionSource(
                sp.GetRequiredService<IDeviceIdentitySource>(),
                sp.GetService<ITranscriptFactsCache>(),
                sp.GetService<ISessionRepositoryResolver>()));

        services.AddKeyedSingleton<IAgentSessionSource>(
            RecordedSourceKey,
            (sp, _) => new RecordedAgentSessionSource(sp.GetService<IAgentSessionRecordStore>()));

        // Watched for a session that ends: every reading anybody takes is where an
        // archive or a delete is noticed, because the desktop app's store raises nothing
        // (SessionEndWatchingSource). Notifications is resolved when an end is noticed
        // and not here, so a context whose answer handler reads sessions cannot make
        // the two singletons wait on each other; a host that composed none closes
        // nothing.
        // And the question relay read in last (local ADR 0041): a live session holding an
        // open waiting question reads Waiting. Resolved per reading for the reason
        // Notifications is: a host that composed no relay gets the list unchanged.
        services.AddSingleton<IAgentSessionSource>(sp =>
            new WaitingSessionSource(
                new SessionEndWatchingSource(
                    new CompositeAgentSessionSource([.. sp.GetKeyedServices<IAgentSessionSource>(KeyedService.AnyKey)]),
                    sp.GetService<INotifications>,
                    sp.GetService<ILogger<SessionEndWatchingSource>>(),
                    sp.GetService<QuestionRelay>),
                sp.GetService<QuestionRelay>,
                sp.GetService<ILogger<WaitingSessionSource>>()));

        // What a loop has room for (local ADR 0051 §4), over the relay-applied sessions
        // above so Waiting is not counted. Every other port is optional: a figure whose
        // store a host did not compose reads unavailable, and only the desktop head
        // registers an IMachineLoad.
        services.AddSingleton<ICapacityReader>(sp =>
            new CapacityReader(
                sp.GetRequiredService<IAgentSessionSource>(),
                sp.GetService<ISessionRequestStore>(),
                sp.GetService<IClaudeApiRequestStore>(),
                sp.GetService<IAgentSessionRecordStore>(),
                sp.GetService<IMachineLoad>(),
                sp.GetService<TimeProvider>(),
                sp.GetService<ILogger<CapacityReader>>()));

        // Backlog's limits on the orchestrating agents (local ADR 0080 §4–§6), over the
        // settings the person set, the runs' recorded usage and the dispatched sessions. Only
        // where a host composed the settings store: one without it holds nothing back.
        services.AddSingleton<IAgentLimitsReader>(sp =>
            sp.GetService<IAgentLimitStore>() is { } settings
                ? new AgentLimitsReader(
                    settings,
                    sp.GetService<IDeliveryRunSource>(),
                    sp.GetService<ISessionRequestStore>(),
                    sp.GetRequiredService<IAgentSessionSource>(),
                    sp.GetService<TimeProvider>(),
                    sp.GetService<ILogger<AgentLimitsReader>>())
                : new NoAgentLimits(sp.GetService<TimeProvider>()));

        // The delivery runs go in with the sessions rather than behind a call of their
        // own, and that is the opposite of the choice AddAgentActivitySource makes.
        // The activity port is a separate call because a host wanting the session
        // list is not thereby asking for hundreds of megabytes of transcript; the run
        // files are a few tens of megabytes read by the same pane that shows the
        // sessions, and there is no consumer of one port that does not want the
        // other. A host that composed the pane gets both, which is what the pane
        // injects. The port itself stays separate so the two readings can be tested
        // and replaced apart.
        services.AddSingleton<IDeliveryRunSource>(sp =>
            new LocalDeliveryRunSource(sp.GetRequiredService<IDeviceIdentitySource>()));

        // The writing half, beside the reading one. GetService and not
        // GetRequiredService for the activator: it is the shell's own type, composed
        // by a host that has a window, and a headless host recording runs is a host
        // whose open_dashboard honestly answers that there is nothing to bring
        // forward — not a startup failure over a window nobody asked for.
        // The latest sync verdict per devbook chapter, kept beside the run files the
        // verdicts arrive on: finish_run files them, the Devbook panes read them.
        services.AddSingleton<IDevbookSyncVerdicts>(_ =>
            new DevbookSyncVerdictStore(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude")));

        // The signal an open Sessions pane re-reads its runs on, raised by the lifecycle
        // after every run write. One for the process (local ADR 0043, §5): the MCP
        // listener writes through the lifecycle on a request thread, and every window's
        // pane listens on the instance the container hands it. TryAdd, so a host or a
        // test that composed its own first keeps it.
        services.TryAddSingleton<IDeliveryRunChangeSignal, DeliveryRunChangeSignal>();

        services.AddSingleton<IDeliverySurfaceLifecycle>(sp =>
            new LocalDeliverySurfaceLifecycle(
                sp.GetRequiredService<IDeviceIdentitySource>(),
                sp.GetService<ISessionsSurfaceActivator>(),
                sp.GetService<IDevbookSyncVerdicts>(),
                sp.GetService<INotifications>,
                sp.GetService<ILogger<LocalDeliverySurfaceLifecycle>>(),
                sp.GetService<ISessionRepositoryResolver>(),
                // Resolved per call: the desktop shell composes it, after this registration.
                sp.GetService<ISessionPullRequestStates>,
                sp.GetService<TimeProvider>(),
                sp.GetService<IDeliveryRunChangeSignal>()));

        // A finished run's screenshots, read through the evidence manifest a stage names
        // on the repository's evidence ref, so they outlive the worktree. GetService:
        // a host without the Devbook folder source keeps the file names.
        services.TryAddSingleton<IDeliveryRunEvidence>(sp =>
            new DeliveryRunEvidenceFrames(sp.GetService<IDevbookFolderSource>()));

        // And the measured half of the same runs: the hook events a session forwards,
        // attributed to the run it is driving. A singleton because it carries each
        // session's transcript cursors from one event to the next.
        services.AddSingleton<IDeliveryRunTelemetry>(_ => new DeliveryRunTelemetry());

        return services;
    }

    /// <summary>
    /// Wires the adapter that answers <see cref="IAgentActivitySource"/>: when the
    /// agents on this machine were actually producing, read out of the bodies of the
    /// transcripts the session source only stats — and the merged source every
    /// consumer asks for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A separate call rather than part of <see cref="AddAgentSessionSource"/>, because
    /// the two ports are separate for a reason a shared registration would quietly
    /// undo: a host that wants the session list is not thereby asking for hundreds of
    /// megabytes of transcript to be parsed. One call per port keeps that a decision
    /// somebody made.
    /// </para>
    /// <para>
    /// <see cref="ServiceProviderServiceExtensions.GetService{T}"/> for the cache and
    /// not <c>GetRequiredService</c> — the cache is an optimisation, and a host that has
    /// not registered one still gets correct figures, slowly. A required dependency here
    /// would turn "this host did not compose a cache" into a startup failure over
    /// something that only ever costs time.
    /// </para>
    /// <para>
    /// The same shape as <see cref="AddAgentSessionSource"/>, for the same argument:
    /// the local reader is keyed and the unkeyed registration is a composite from the
    /// first day. A host that composes only this call gets a composite of one, which
    /// behaves exactly as the reader did; a host that also composes session
    /// replication gets a composite of two, in either order, and Insights'
    /// adapter — the one consumer — sees the other machines' runs and waits without
    /// learning that there is more than one place an interval can come from.
    /// </para>
    /// <para>
    /// Singletons, as the session sources are, and the local activity adapter keeps a
    /// memory the way the Claude session reader does, through the same
    /// <see cref="ResumableFileMemory{TFold, TValue}"/>: what each event file was found
    /// to hold, keyed on its length and write time, and — for the few written in the last
    /// day — where its read stopped and the events it left, so a refresh still walks
    /// every folder but opens only the files that moved, and reads only what was appended
    /// to them. The cache behind the port stays the layer that survives a restart, keyed
    /// on files rather than on this object's lifetime. The memory is safe to share for
    /// the reason the session reader's is: a read only ever replaces an entry with the
    /// same file read again.
    /// </para>
    /// </remarks>
    public static IServiceCollection AddAgentActivitySource(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddKeyedSingleton<IAgentActivitySource>(
            LocalActivitySourceKey,
            (sp, _) => new LocalAgentActivitySource(
                sp.GetRequiredService<IDeviceIdentitySource>(),
                sp.GetService<IAgentActivityCache>()));

        services.AddKeyedSingleton<IAgentActivitySource>(
            RecordedActivitySourceKey,
            (sp, _) => new RecordedAgentActivitySource(sp.GetService<IAgentSessionRecordStore>()));

        services.AddSingleton<IAgentActivitySource>(sp =>
            new CompositeAgentActivitySource([.. sp.GetKeyedServices<IAgentActivitySource>(KeyedService.AnyKey)]));

        // The keeper reads the local readers and nothing else, so a record is never
        // amended from a replicated reading or from itself. Registered here because it
        // needs both of this module's local readers, and it is a no-op on a host that
        // composed no record store.
        services.AddSingleton<ISessionRecordKeeper>(sp =>
            new SessionRecordKeeper(
                sp.GetRequiredKeyedService<IAgentSessionSource>(LocalSourceKey),
                sp.GetKeyedService<IAgentActivitySource>(LocalActivitySourceKey),
                sp.GetService<IAgentSessionRecordStore>(),
                sp.GetService<TimeProvider>() ?? TimeProvider.System,
                sp.GetService<ISessionRecordPublisher>()));

        return services;
    }

    /// <summary>
    /// Wires <see cref="SessionValidationAnswers"/>, the handler of the answers to a run's
    /// Personal Validation question, with the Tasks port an Approve + follow-up files
    /// through. A singleton, as every answer handler is, over Work's port, which is scoped
    /// like the rest of the Work module: each filing resolves it in a scope of its own
    /// rather than holding one instance for the life of the process. A host that composed
    /// no Tasks gets the approval recorded without a follow-up.
    /// </summary>
    public static IServiceCollection AddSessionValidationAnswers(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Singleton<INotificationAnswerHandler, SessionValidationAnswers>(sp =>
            new SessionValidationAnswers(
                sp.GetRequiredService<IDeliverySurfaceLifecycle>(),
                sp.GetService<ILogger<SessionValidationAnswers>>(),
                new ScopedTaskFollowUps(sp.GetRequiredService<IServiceScopeFactory>()),
                sp.GetService<QuestionRelay>())));

        return services;
    }

    /// <summary>Work's <see cref="ITaskFollowUps"/>, resolved in a scope of its own per
    /// filing.</summary>
    private sealed class ScopedTaskFollowUps(IServiceScopeFactory scopes) : ITaskFollowUps
    {
        public async Task<Result<Guid>> FileAfterAsync(TaskFollowUpRequest request, CancellationToken cancellationToken = default)
        {
            var scope = scopes.CreateAsyncScope();

            await using (scope.ConfigureAwait(false))
            {
                if (scope.ServiceProvider.GetService<ITaskFollowUps>() is not { } followUps)
                {
                    return Error.Unexpected("sessions.follow_ups_not_composed", "This host composed no Tasks follow-ups.");
                }

                return await followUps.FileAfterAsync(request, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
