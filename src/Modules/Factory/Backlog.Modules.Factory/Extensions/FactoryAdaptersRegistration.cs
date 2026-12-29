using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Factory.Autonomy;
using Backlog.Modules.Factory.Contracts;
using Backlog.Modules.Factory.FileSystem;
using Backlog.Modules.Factory.Gates;
using Backlog.Modules.Factory.Git;
using Backlog.Modules.Factory.GitHub;
using Backlog.Modules.Factory.Mcp;
using Backlog.Modules.Factory.Notifications;
using Backlog.Modules.Factory.Repositories;
using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Factory.Sessions;
using Backlog.Modules.Factory.Shipping;
using Backlog.Modules.Factory.Sync;
using Backlog.Modules.Factory.Work;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sync.Contracts.Services;
using Backlog.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Factory.Extensions;

/// <summary>What a desktop head composes for the Factory (local ADR 0094 §22).</summary>
public static class FactoryAdaptersRegistration
{
    /// <summary>
    /// Registers the Factory module over its file stores under <paramref name="rootDirectory"/>
    /// — asked on every call, so a moved backlog takes its state along — the reads of a
    /// repository's <c>.devbook/factory.json</c> from its clone and its default branch, its
    /// proposals as pull requests through Repository Management, and
    /// <see cref="FactoryConfigurationReplication"/> behind
    /// <see cref="IFactoryConfigurationReplication"/>, transient like the exchange that asks for
    /// it; the autonomy record's file store and its GitHub facts source.
    /// </summary>
    public static IServiceCollection AddFactory(this IServiceCollection services, Func<IServiceProvider, Func<string>> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        services.TryAddSingleton(sp => new FactoryConfigurationStore(rootDirectory(sp)));
        services.TryAddSingleton<IFactoryLocalStore>(sp => sp.GetRequiredService<FactoryConfigurationStore>());
        // A repository's committed configuration (local ADR 0094 §22): its clone's HEAD
        // first, then its default branch on GitHub in the read a raise already makes. A host
        // without the registry gets the module's unreadable source.
        services.TryAddSingleton<IFactoryConfigurationFiles>(sp =>
            sp.GetService<GitHubSettingsStore>() is { } registry
                ? new GitHubFactoryConfigurationFiles(
                    alias => registry.Current.Find(alias),
                    sp.GetService<IGitHubDefaultBranchSafeguardsClient>(),
                    new ClonedFactoryConfigurationFiles(alias => registry.Current.Find(alias)?.CloneDirectory))
                : new UnreadableFactoryConfigurationFiles());
        // The autonomy record beside them, in its own folder (local ADR 0094 §22), and the facts a
        // raise reads from the default branch on GitHub (§24). A host without GitHub registered
        // gets the module's unknown-facts source, which raises nothing above Assisted.
        services.TryAddSingleton(sp => new FactoryAutonomyStore(rootDirectory(sp)));
        services.TryAddSingleton<IFactoryAutonomyStore>(sp => sp.GetRequiredService<FactoryAutonomyStore>());
        services.TryAddSingleton<IAutonomyRepositoryFactsSource>(sp =>
            sp.GetService<GitHubSettingsStore>() is { } settings
            && sp.GetService<IGitHubDefaultBranchSafeguardsClient>() is { } safeguards
                ? new GitHubAutonomyRepositoryFacts(alias => settings.Current.Find(alias), safeguards)
                : new UnknownAutonomyRepositoryFacts());
        // An edit that passes is proposed as a pull request through Repository Management (local
        // ADRs 0102 and 0094 §22), by the registry's owner/name. A host without the registry
        // gets the module's unavailable proposals, and keeps every passing edit as a draft.
        services.TryAddSingleton<IFactoryProposals>(sp =>
            sp.GetService<GitHubSettingsStore>() is { } repositories
            && sp.GetService<IPullRequestProposals>() is { } proposals
                ? new RepositoryFactoryProposals(proposals, sp.GetService<IPullRequests>(), alias => repositories.Current.Find(alias)?.FullName)
                : new UnavailableFactoryProposals());
        services.TryAddTransient<IFactoryConfigurationReplication, FactoryConfigurationReplication>();
        services.AddFactoryModule();
        services.AddFactorySequencer(rootDirectory);

        return services;
    }

    /// <summary>
    /// The sequencer (local ADR 0094 §22, §25 and §26): the run store under the storage folder, the
    /// worktree read through git, a run's record read and its approval written through the
    /// delivery surface's port, the entry moved through Work's, and no stand-in reviewer until a
    /// host registers one — so a run at Factory or Dark waits for the person. Answers
    /// <see cref="IDeliveryRunSequencer"/> for <c>start_run</c>, and resolves a repository through
    /// the GitHub registry.
    /// </summary>
    private static IServiceCollection AddFactorySequencer(this IServiceCollection services, Func<IServiceProvider, Func<string>> rootDirectory)
    {
        services.TryAddSingleton<ISequencerRunStore>(sp => new SequencerRunStore(rootDirectory(sp)));
        services.TryAddSingleton(_ => new GitRunWorkspace());
        services.TryAddSingleton<IRunWorkspace>(sp => sp.GetRequiredService<GitRunWorkspace>());
        services.TryAddSingleton<IRunRecords>(sp => new SessionRunRecords(sp.GetRequiredService<IDeliverySurfaceLifecycle>()));
        services.TryAddSingleton<IEntryStatusMover>(sp => new WorkEntryStatus(sp.GetRequiredService<IServiceScopeFactory>()));
        services.TryAddSingleton<IStandInReviewer, UnavailableStandInReviewer>();
        // The gates Backlog holds at run time (§26 and §2): the facts through Work's and Repository
        // Management's published surfaces, the notices through Notifications and the question
        // relay, the resume through Sessions' request queue — each resolved when asked, so a host
        // that composes one later, or none, still starts.
        services.TryAddSingleton<IGateFacts>(sp => new BacklogGateFacts(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetService<IPullRequests>(),
            sp.GetRequiredService<GitRunWorkspace>().ReadHeadBranchAsync));
        services.TryAddSingleton<IGateNotices>(sp => new NotificationGateNotices(
            () => sp.GetService<NotificationPublishing>(),
            () => sp.GetService<IQuestionRelay>(),
            sp.GetService<IDeliverySurfaceLifecycle>()));
        services.TryAddSingleton<IRunResumer>(sp => new SessionRequestResumer(() => sp.GetService<ISessionRequestStore>(), sp.GetService<TimeProvider>()));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<INotificationAnswerHandler, FactoryGateAnswers>());
        // What a project manager's check-in releases when it decides no gates (local ADR 0094 §17).
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IProjectManagerHolds, FactoryGateHolds>());
        // The open pull requests limit's count (§27), through Repositories' surface; a host without
        // it counts nothing, and no run starts at Factory or Dark there.
        services.TryAddSingleton<IOpenPullRequestCount>(sp =>
            sp.GetService<IPullRequests>() is { } pullRequests
                ? new RepositoryOpenPullRequestCount(pullRequests)
                : new UnreadableOpenPullRequestCount());
        // The repository's project manager (local ADR 0094 §17): whether one is checked in, read
        // from Sessions' loops, and the queue approval a run carries, from its request queue and,
        // for a plan's child run, whether the plan's session still runs.
        services.TryAddSingleton<IProjectManagerGates>(sp => new SessionProjectManagerGates(
            () => sp.GetService<IProjectManagerPresence>(),
            () => sp.GetService<ISessionRequestStore>(),
            sp.GetService<IDeliverySurfaceLifecycle>(),
            sp.GetService<IServiceScopeFactory>(),
            () => sp.GetService<IAgentSessionSource>()));
        // The spend a project manager's approval is checked against (§17, §18), through Sessions'
        // limits, resolved when asked; a host without them approves nothing a project manager asks.
        services.TryAddSingleton<IAgentSpendLimits>(sp => new SessionAgentSpendLimits(() => sp.GetService<IAgentLimitsReader>()));
        services.TryAddSingleton(sp => new FactorySequencing(
            sp.GetRequiredService<IFactoryConfigurations>(),
            sp.GetRequiredService<IFactoryAutonomy>(),
            sp.GetRequiredService<ISequencerRunStore>(),
            sp.GetRequiredService<IRunWorkspace>(),
            sp.GetRequiredService<IRunRecords>(),
            sp.GetRequiredService<IEntryStatusMover>(),
            sp.GetRequiredService<IStandInReviewer>(),
            sp.GetService<TimeProvider>(),
            gateFacts: sp.GetRequiredService<IGateFacts>(),
            notices: sp.GetRequiredService<IGateNotices>(),
            resumer: sp.GetRequiredService<IRunResumer>(),
            pauses: sp.GetService<IRepositoryPauses>(),
            openPullRequests: sp.GetRequiredService<IOpenPullRequestCount>(),
            pauseNotices: sp.GetService<IMergeQueueNotices>(),
            projectManagers: sp.GetRequiredService<IProjectManagerGates>(),
            files: sp.GetService<IFactoryConfigurationFiles>(),
            spend: sp.GetRequiredService<IAgentSpendLimits>()));
        services.TryAddSingleton(sp => new ParkedRunWatch(
            sp.GetRequiredService<FactorySequencing>(),
            () => sp.GetService<IAppFeatureSettings>()?.IsEnabled(FactoryFeatures.Factory) == true,
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<ParkedRunWatch>>()));
        services.TryAddSingleton(sp => new SequencerRepositories(repository =>
            sp.GetService<GitHubSettingsStore>()?.Current.Find(repository) is { } found
                ? (found.Alias, found.FullName)
                : null));
        services.TryAddSingleton<IDeliveryRunSequencer>(sp => new FactoryRunSequencer(
            sp.GetRequiredService<FactorySequencing>(),
            sp.GetRequiredService<SequencerRepositories>().Resolve,
            sp.GetService<IAppFeatureSettings>(),
            sp.GetRequiredService<GitRunWorkspace>().ReadOriginRepositoryAsync));

        return services.AddShipFlow(rootDirectory);
    }

    /// <summary>
    /// The ship flow (local ADR 0094 §2) and the merge queue after it (§27): its watches beside the runs, the pull request read
    /// through Repositories' contract, ship requests queued in Sessions' queue, a stop told through
    /// Notifications, and the timer a head resolves at startup. Repositories' contract is
    /// required: a host that registers the Factory registers Repositories too. A host without a
    /// session queue queues nothing and stops the flow, and one without notifications stops it
    /// silently.
    /// </summary>
    private static IServiceCollection AddShipFlow(this IServiceCollection services, Func<IServiceProvider, Func<string>> rootDirectory)
    {
        services.TryAddSingleton<IShipWatchStore>(sp => new ShipWatchStore(rootDirectory(sp)));
        services.TryAddSingleton<IShipPullRequests>(sp => new RepositoryShipPullRequests(
            sp.GetRequiredService<IPullRequests>(),
            sp.GetRequiredService<IPullRequestReviewActivity>()));
        services.TryAddSingleton<IShipSessionQueue>(sp => new SessionShipQueue(sp.GetService<ISessionRequestStore>(), sp.GetService<TimeProvider>()));
        services.TryAddSingleton<IShipNotices>(sp => new ShipStopNotices(
            () => sp.GetService<NotificationPublishing>(),
            sp.GetService<ILogger<ShipStopNotices>>()));
        services.TryAddSingleton(sp => new ShipFlow(
            sp.GetRequiredService<ISequencerRunStore>(),
            sp.GetRequiredService<IShipWatchStore>(),
            sp.GetRequiredService<IFactoryAutonomy>(),
            sp.GetRequiredService<IRunRecords>(),
            sp.GetRequiredService<IRunWorkspace>(),
            sp.GetRequiredService<IStandInReviewer>(),
            sp.GetRequiredService<IShipPullRequests>(),
            sp.GetRequiredService<IShipSessionQueue>(),
            sp.GetRequiredService<IShipNotices>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<IRepositoryPauses>()));
        // The merge queue behind the ship flow (local ADR 0094 §27): its merges and pauses beside
        // the watches, every act through Repositories' surface, its notices through
        // Notifications. The same timer drives it, after the ship flow's look.
        services.TryAddSingleton(sp => new MergeQueueStore(rootDirectory(sp)));
        services.TryAddSingleton<IMergeQueueStore>(sp => sp.GetRequiredService<MergeQueueStore>());
        services.TryAddSingleton<IRepositoryPauses>(sp => sp.GetRequiredService<MergeQueueStore>());
        // The map's view of a pause and the person's Resume (§27), by the registry's alias.
        services.TryAddSingleton<IFactoryPauses>(sp => new FactoryPauses(
            sp.GetRequiredService<IRepositoryPauses>(),
            sp.GetRequiredService<IMergeQueueNotices>(),
            alias => sp.GetRequiredService<SequencerRepositories>().Resolve(alias)?.FullName,
            sp.GetService<TimeProvider>()));
        services.TryAddSingleton<IMergeQueueActs>(sp => new RepositoryMergeQueueActs(
            sp.GetRequiredService<IPullRequests>(),
            sp.GetRequiredService<IBranchChecks>(),
            sp.GetRequiredService<IPullRequestReverts>()));
        services.TryAddSingleton<IMergeQueueNotices>(sp => new MergeQueueNotices(
            () => sp.GetService<NotificationPublishing>(),
            sp.GetService<ILogger<MergeQueueNotices>>()));
        services.TryAddSingleton(sp => new MergeQueue(
            sp.GetRequiredService<ISequencerRunStore>(),
            sp.GetRequiredService<IShipWatchStore>(),
            sp.GetRequiredService<IFactoryAutonomy>(),
            sp.GetRequiredService<IShipPullRequests>(),
            sp.GetRequiredService<IMergeQueueStore>(),
            sp.GetRequiredService<IMergeQueueActs>(),
            sp.GetRequiredService<IMergeQueueNotices>(),
            sp.GetService<TimeProvider>()));
        services.TryAddSingleton(sp => new ShipWatchTimer(
            sp.GetRequiredService<ShipFlow>(),
            sp.GetService<IAppFeatureSettings>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<ShipWatchTimer>>(),
            sp.GetRequiredService<MergeQueue>()));

        return services;
    }
}