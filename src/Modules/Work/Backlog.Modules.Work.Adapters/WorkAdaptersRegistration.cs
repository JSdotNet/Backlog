using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Work.Abstractions.Plans.Services;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Adapters.FileSystem;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Tasks;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Work.Adapters;

/// <summary>
/// Wires the file-system adapters that answer Work's ports and its joins with the
/// contexts beside it (local ADR 0074 §2): a roadmap item's rollup of the backlog
/// entries, devbook chapters and Brain notes it gathers (<see cref="IRoadmapItemRollup"/>),
/// the reader's typed pace from the settings file (<see cref="IPlanningVelocitySettings"/>),
/// the actual hours a day head shows (<see cref="IRoadmapActualHours"/>), the state of
/// the agent sessions and pull requests a task links to (<see cref="ILinkedSessionStates"/>,
/// <see cref="ILinkedPullRequestStates"/>), and the session queue's icons, order and
/// attention (<see cref="IEntrySessionRequests"/>, <see cref="IPlanSessionRequests"/>,
/// <see cref="ISessionQueueOrder"/>). Where the task and the plan meet inside Work is the
/// module's own, composed by <c>AddWorkJoins</c> (local ADR 0073 §1).
/// <para>
/// One place both hosts and the scope-validation guard call, so the lifetimes cannot
/// drift between the desktop app and the web harness. The rollup captures services the
/// module registers as <c>Scoped</c> (<see cref="IRoadmapPlanning"/> and
/// <see cref="ITaskItems"/>), so it is <c>Scoped</c> too: a singleton over a scoped
/// dependency is a captive dependency that a validating root provider refuses to build.
/// </para>
/// </summary>
public static class WorkAdaptersRegistration
{
    /// <summary>
    /// Registers Work's adapters. Call after <c>AddTasksModule</c> and
    /// <c>AddRoadmapModule</c> (which supply the scoped ports these adapters capture) and
    /// after <see cref="WorkspaceSettingsStore"/> (which the rollup reads the storage root
    /// from). The session and pull request sources are resolved when first asked for, so
    /// <c>AddAgentSessionSource</c> may come after this call; a host that composed none
    /// answers with nothing, and the backlog's badges draw without a state.
    /// </summary>
    public static IServiceCollection AddWorkAdapters(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The rollup also captures the storage root, read per call rather than
        // pinned, so it stays a factory — but a scoped one, resolving its scoped
        // ITaskItems from the same scope the request runs in, per call: the backlog's
        // plan import reaches the roadmap importer, which gathers through this, so
        // taking the backlog in the constructor deadlocks the scope, as for the
        // finished work AddWorkJoins registers. The session source is optional: it dates work its entry
        // left undated, and a host without one draws the entries' own dates, as before.
        //
        // The Brain's notes are read through Work's own port (local ADR 0053): none
        // in a host without a Brain, the Brain's database where its adapters replace
        // this empty answer. A singleton either way — it holds no scoped service.
        services.TryAddSingleton<IRoadmapBrainNotes, NoRoadmapBrainNotes>();
        services.AddScoped<IRoadmapItemRollup>(sp =>
            new RoadmapItemRollupService(
                () => sp.GetRequiredService<ITaskItems>(),
                () => sp.GetRequiredService<WorkspaceSettingsStore>().RootDirectory,
                sp.GetService<IAgentSessionSource>(),
                sp.GetService<TimeProvider>(),
                sp.GetService<IRoadmapBrainNotes>()));

        // A finished plan's project note and its move to the archive (local ADR 0052 §5),
        // scoped as the rollup it reads is. The Brain's areas are its adapter's answer:
        // a host that composed no Brain has none, so nothing is ever finished there.
        services.AddScoped<IRoadmapProjectNoteArchive>(sp =>
            new RoadmapProjectNoteArchive(
                sp.GetRequiredService<IRoadmapPlanning>(),
                sp.GetRequiredService<IRoadmapItemRollup>(),
                sp.GetService<IRoadmapProjectNotes>(),
                sp.GetService<ShellNavigationStore>()));

        // Singleton, unlike the adapters above, and deliberately: this one captures no
        // scoped service — only the settings store, which is a singleton in both
        // hosts — so there is no captive dependency to avoid, and the reader's typed
        // pace is one per-device figure rather than something a request owns. It
        // reads through to the store on every call, so a pace changed on the roadmap
        // is live without a restart.
        services.AddSingleton<IPlanningVelocitySettings, PlanningVelocitySource>();

        // The same file is the pace document that travels between devices (local ADR
        // 0018): Work's replication port reads and writes it through its store
        // port. A singleton over the singleton store, for the reason the line above is.
        services.AddSingleton<IRoadmapReplicaStore>(sp => sp.GetRequiredService<PlanningVelocitySettingsStore>());

        // The actual hours a begun day head shows, read from the merged agent activity
        // the Insights view reads (ADR 0019). A singleton over singletons: the activity
        // source, the clock and the feature switches. Each is optional, so a host that
        // composed no Sessions activity still resolves the port and it answers that it
        // cannot state the hours. Resolved in the factory rather than at this call, so
        // AddAgentActivitySource may come after it.
        services.AddSingleton(sp =>
            new RoadmapActualHours(
                sp.GetService<IAgentActivitySource>(),
                sp.GetService<TimeProvider>(),
                sp.GetService<IAppFeatureSettings>(),
                sp.GetService<IAgentSessionSource>()));
        services.AddSingleton<IRoadmapActualHours>(sp => sp.GetRequiredService<RoadmapActualHours>());

        // The stretches behind those hours, which a head's hours open so the person can
        // check the figure. The same adapter, so the report and the head never disagree.
        services.AddSingleton<IRoadmapHoursReport>(sp => sp.GetRequiredService<RoadmapActualHours>());

        // The roadmap's per-device view choices — the Hours switch (ADR 0019, §4) — kept
        // in the shell's own per-device file beside the surface it reopens on. A singleton
        // over a singleton; a host that composed no such file holds the choice in memory.
        services.AddSingleton<IRoadmapViewPreferences>(sp =>
            new RoadmapViewPreferences(sp.GetService<ShellNavigationStore>()));

        services.AddSingleton<ILinkedSessionStates>(sp =>
            sp.GetService<IAgentSessionSource>() is { } sessions
                ? new LinkedSessionStates(sessions)
                : NoLinkedSessionStates.Instance);

        // The pull requests a task links to, through Repositories' one
        // contract, so the task row shares its cache with the Pull requests pane,
        // Goals and the side panel. A host that composed no contract answers with
        // nothing, the way the session states above do.
        services.AddSingleton<ILinkedPullRequestStates>(sp =>
            sp.GetService<IPullRequests>() is { } pullRequests
                ? new LinkedPullRequestStates(pullRequests)
                : NoLinkedPullRequestStates.Instance);

        // The pull request a plan branch opened, for the Plans view's heading, through the
        // same contract; nothing without one.
        services.AddSingleton<IBranchPullRequests>(sp =>
            sp.GetService<IPullRequests>() is { } pullRequests
                ? new BranchPullRequests(pullRequests)
                : NoBranchPullRequests.Instance);

        // The queue icons that queue an entry session and queue a plan session, over
        // the Sessions context's request queue (local ADR 0038). Only when the host composed
        // the queue: without one nothing is registered and neither icon is offered. One
        // instance answers both ports, a singleton over the singleton store.
        // Without a queue both ports answer with one that is never offered, the way
        // the session states above answer with none.
        services.AddSingleton<SessionRequestActions>(sp =>
            sp.GetService<ISessionRequestStore>() is { } queue
                ? new SessionRequestActions(queue, sp.GetService<IAppFeatureSettings>(), sp.GetService<TimeProvider>(), sp.GetService<DispatcherContact>())
                : SessionRequestActions.NotOffered);
        // Resolved once at startup by each head, the way its sync workers are: a
        // singleton nobody asks for never hears a task write.
        services.AddSingleton(sp => new SessionRequestCompletion(
            sp.GetService<ISessionRequestStore>(),
            async cancellationToken =>
            {
                var scope = sp.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
                await using var disposing = scope.ConfigureAwait(false);

                return await scope.ServiceProvider.GetRequiredService<ITaskItems>().ListAsync(cancellationToken).ConfigureAwait(false);
            },
            sp.GetService<ITaskChangeSignal>(),
            sp.GetService<IAppFeatureSettings>(),
            sp.GetService<ILogger<SessionRequestCompletion>>()));
        services.AddSingleton<IEntrySessionRequests>(sp => sp.GetRequiredService<SessionRequestActions>());
        services.AddSingleton<IPlanSessionRequests>(sp => sp.GetRequiredService<SessionRequestActions>());

        // The queue's order is one across both kinds, so the session queue's Move
        // controls ask the same instance (local ADR 0038 §4, amended).
        services.AddSingleton<ISessionQueueOrder>(sp => sp.GetRequiredService<SessionRequestActions>());

        // What the docked queue shows beside the requests (local ADR 0072 §6): the
        // questions sessions wait on and the Manager's slots, each read where the host
        // composed its store and answered with nothing where it did not.
        services.AddSingleton<ISessionQueueAttention>(sp => new SessionQueueAttentionReader(
            sp.GetService<IWaitingQuestionStore>(),
            sp.GetService<ILoopRegister>(),
            sp.GetService<ILogger<SessionQueueAttentionReader>>()));

        // The stage each plan entry's session has reached (local ADR 0072 §2), off the
        // delivery runs this machine recorded; nothing where the host composed no source.
        services.AddSingleton<IPlanEntryStages>(sp => new PlanEntryStageReader(
            sp.GetService<IDeliveryRunSource>(),
            sp.GetService<IDeliveryRunChangeSignal>(),
            sp.GetService<ILogger<PlanEntryStageReader>>()));

        return services;
    }

    private sealed class NoLinkedSessionStates : ILinkedSessionStates
    {
        public static readonly NoLinkedSessionStates Instance = new();

        public Task<IReadOnlyDictionary<string, LinkedSession>> StatesOfAsync(
            IReadOnlyCollection<string> sessionIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, LinkedSession>>(new Dictionary<string, LinkedSession>());
    }

    private sealed class NoBranchPullRequests : IBranchPullRequests
    {
        public static readonly NoBranchPullRequests Instance = new();

        public Task<BranchPullRequest?> OfHeadBranchAsync(
            string headBranch,
            IReadOnlyCollection<string>? repositories = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<BranchPullRequest?>(null);

        public event Action? Changed
        {
            add { }
            remove { }
        }
    }

    /// <summary>No contract composed: nothing read, nothing kept, and an act names why.</summary>
    private sealed class NoLinkedPullRequestStates : ILinkedPullRequestStates
    {
        public static readonly NoLinkedPullRequestStates Instance = new();

        public event Action<IReadOnlyCollection<LinkedPullRequestKey>>? Changed
        {
            add { }
            remove { }
        }

        public IReadOnlyDictionary<LinkedPullRequestKey, LinkedPullRequest> Kept(IReadOnlyCollection<LinkedPullRequestKey> pullRequests) =>
            new Dictionary<LinkedPullRequestKey, LinkedPullRequest>();

        public Task<LinkedPullRequestRead> StatesOfAsync(
            IReadOnlyCollection<LinkedPullRequestKey> pullRequests,
            bool fresh = false,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new LinkedPullRequestRead(
                new Dictionary<LinkedPullRequestKey, LinkedPullRequest>(),
                new HashSet<string>(StringComparer.OrdinalIgnoreCase)));

        public Task<Result> MergeNowAsync(LinkedPullRequestKey pullRequest, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure(PullRequestErrors.NotConfigured));

        public Task<Result> SetAutoMergeAsync(LinkedPullRequestKey pullRequest, bool enable, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Failure(PullRequestErrors.NotConfigured));
    }
}
