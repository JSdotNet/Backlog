using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Sessions.Extensions;

/// <summary>
/// Wires the adapters that answer <see cref="IAgentSessionSource"/> and, beside it,
/// <see cref="IDeliveryRunSource"/>. A host must register <see cref="IDeviceIdentitySource"/>
/// before calling this: every session read is stamped with this device's id.
/// </summary>
/// <remarks>Singletons, because the readers remember each file between reads and reread only
/// what moved.</remarks>
public static class SessionsAdapterRegistration
{
    /// <summary>
    /// The key the local reader is registered under, keeping it out of the unkeyed slot
    /// the composite (which collects <c>KeyedService.AnyKey</c>) occupies.
    /// <para>
    /// Public for the question relay's own lookup, which needs this machine's sessions
    /// without the decorators on the unkeyed port.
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
    /// The unkeyed registration is always a composite of the keyed parts, resolved
    /// lazily, so session replication can add a part in either order; decorating the
    /// first registration would make the merged list depend on line order.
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
        // And the question relay read in last (local ADR 0094 §8): a live session holding an
        // open waiting question reads Waiting. Resolved per reading for the reason
        // Notifications is: a host that composed no relay gets the list unchanged.
        services.AddSingleton<IAgentSessionSource>(sp =>
            new WaitingSessionSource(
                new SessionEndWatchingSource(
                    new CompositeAgentSessionSource([.. sp.GetKeyedServices<IAgentSessionSource>(KeyedService.AnyKey)]),
                    sp.GetService<NotificationPublishing>,
                    sp.GetService<ILogger<SessionEndWatchingSource>>(),
                    sp.GetService<QuestionRelay>),
                sp.GetService<QuestionRelay>,
                sp.GetService<ILogger<WaitingSessionSource>>()));

        // The plan usage Claude reports, per account folder on this machine (local ADR 0094 §13).
        services.TryAddSingleton<IPlanUsageReader>(_ =>
            new ClaudePlanUsageReader(HerdrClaudeFolders.ForThisMachine(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude")).Current));

        // What a loop has room for (local ADR 0094 §13), over the relay-applied sessions
        // above so Waiting is not counted. Every other port is optional: a figure whose
        // store a host did not compose reads unavailable, and only the desktop head
        // registers an IMachineLoad.
        services.AddSingleton<ICapacityReader>(sp =>
            new CapacityReader(
                sp.GetRequiredService<IAgentSessionSource>(),
                sp.GetService<ISessionRequestStore>(),
                sp.GetService<IPlanUsageReader>(),
                sp.GetService<IMachineLoad>(),
                sp.GetService<TimeProvider>(),
                sp.GetService<ILogger<CapacityReader>>()));

        // Backlog's limits on the orchestrating agents (local ADR 0094 §18–§20), over the
        // settings the person set, the runs' recorded usage and the dispatched sessions. Only
        // where a host composed the settings store: one without it holds nothing back.
        services.AddSingleton<IAgentLimitsReader>(sp =>
            sp.GetService<IAgentLimitStore>() is { } settings
                ? new AgentLimitsReader(
                    settings,
                    sp.GetService<IDeliveryRunSource>(),
                    sp.GetService<ISessionRequestStore>(),
                    sp.GetRequiredService<IAgentSessionSource>(),
                    sp.GetService<IAgentSessionRecordStore>(),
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
        // after every run write. One for the process (local ADR 0098 §7): the MCP
        // listener writes through the lifecycle on a request thread, and every window's
        // pane listens on the instance the container hands it. TryAdd, so a host or a
        // test that composed its own first keeps it.
        services.TryAddSingleton<IDeliveryRunChangeSignal, DeliveryRunChangeSignal>();

        services.AddSingleton<IDeliverySurfaceLifecycle>(sp =>
            new LocalDeliverySurfaceLifecycle(
                sp.GetRequiredService<IDeviceIdentitySource>(),
                sp.GetService<ISessionsSurfaceActivator>(),
                sp.GetService<IDevbookSyncVerdicts>(),
                sp.GetService<NotificationPublishing>,
                sp.GetService<ILogger<LocalDeliverySurfaceLifecycle>>(),
                sp.GetService<ISessionRepositoryResolver>(),
                // Resolved per call: the desktop shell composes it, after this registration.
                sp.GetService<ISessionPullRequestStates>,
                sp.GetService<TimeProvider>(),
                sp.GetService<IDeliveryRunChangeSignal>(),
                // Resolved per call: the Factory's sequencer reads run records through this
                // lifecycle, so a constructor dependency would be a cycle.
                sp.GetService<IDeliveryRunSequencer>));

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
    /// Wires the adapter that answers <see cref="IAgentActivitySource"/>: when the agents on this
    /// machine were producing, read out of the transcript bodies, merged with the other sources.
    /// Without a registered cache the figures are correct, only slower.
    /// </summary>
    /// <remarks>A call of its own, so a host that wants the session list does not also parse the
    /// transcript bodies. A singleton, because the local reader remembers each event file.</remarks>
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

    /// <summary>
    /// Wires <see cref="IMachineRegistry"/>, the machines this installation knows, over the
    /// kernel's device identity and the session records (local ADR 0085 §3, local ADR 0103).
    /// A host must register <see cref="IDeviceIdentitySource"/> first. The session source is
    /// optional: a host that composes none still knows this machine.
    /// </summary>
    public static IServiceCollection AddMachineRegistry(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IMachineRegistry>(sp => new SessionMachineRegistry(
            sp.GetRequiredService<IDeviceIdentitySource>(),
            sp.GetService<IAgentSessionSource>()));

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
