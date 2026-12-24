using Backlog.Desktop.UI.Devbook;
using Backlog.Desktop.UI.PullRequests;
using Backlog.Modules.Work.UI.Tasks;
using Backlog.Modules.Capture.Contracts;
using Backlog.Modules.Factory.UI;
using Backlog.Modules.Insights.UI;
using Backlog.Modules.Inbox.UI;
using Backlog.Modules.Notifications.UI;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.UI.PullRequests;
using Backlog.Modules.Sessions.Contracts;
using Backlog.Modules.Sessions.UI;
using Backlog.Modules.Work.Contracts.Tasks.Connectors;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Handlers;
using Backlog.UI.Components.Feedback;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.Shell;

/// <summary>
/// What the takeover surfaces read from the window they are shown in: the repository scope,
/// the hues, the entries a session or a pull request names, a pull request's chip, the
/// repository each notification is about, and the Inbox's Capture. One set per window, built
/// from its <see cref="TasksDesktopState"/> and navigator, so jumps land in that window.
/// </summary>
/// <remarks>Decision: local ADR 0098 §5</remarks>
public static class ShellSurfaceWiring
{
    /// <summary>The test id of the toast when the session list is switched off.</summary>
    public const string SessionsOffTestId = "tasks-session-sessions-off";

    public static IServiceCollection AddShellSurfaceWiring(this IServiceCollection services, ServiceLifetime windowStateLifetime)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.Add(new ServiceDescriptor(
            typeof(ShellTaskReferences),
            sp => new ShellTaskReferences(
                sp.GetRequiredService<TasksDesktopState>(),
                sp.GetService<ITaskLookup>(),
                sp.GetRequiredService<ISurfaceNavigator>(),
                sp.GetService<IToastChannel>()),
            windowStateLifetime));

        services.Add(new ServiceDescriptor(
            typeof(SessionsSurfaceWiring),
            sp =>
            {
                var state = sp.GetRequiredService<TasksDesktopState>();
                var references = sp.GetRequiredService<ShellTaskReferences>();
                return new SessionsSurfaceWiring
                {
                    RepositoryScope = () => state.SelectedRepositoryAliases,
                    RepositoryAlias = state.RepositoryAliasFor,
                    RepositoryColour = state.RepositoryColourFor,
                    OpenTask = references.OpenTaskAsync,
                    SessionTask = references.SessionTaskFor,
                    // How a pull request a session leads to stands, as its readiness
                    // verdict: read by number through Repositories' contract
                    // (local ADR 0102) and judged the way the pull requests list judges
                    // it, so one pull request wears one chip on both screens. Null
                    // without the contract or a registered repository. A pull request it
                    // finds merged or closed closes the notifications about it.
                    PullRequestStatus = pull => SessionPullRequestStatuses.ReadAsync(
                        sp.GetService<IPullRequests>(),
                        pull,
                        sp.GetService<PullRequestSubjects>()),
                    // A Waiting row's Answer: the notification centre, in this window,
                    // open on the question's notification — offered only while the
                    // catalog offers the centre, since the flag can go off while a
                    // published question is still open.
                    AnswerQuestionOffered = () => sp.GetRequiredService<ISurfaceCatalog>()
                        .TryGet(NotificationsSurfaceRegistration.SurfaceId, out _),
                    AnswerQuestion = notificationId =>
                    {
                        sp.GetRequiredService<ISurfaceNavigator>().Show(
                            NotificationsSurfaceRegistration.SurfaceId,
                            new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                [NotificationsSurfaceRegistration.NotificationKey] = notificationId.ToString()
                            });
                        return Task.CompletedTask;
                    },
                };
            },
            windowStateLifetime));

        services.Add(new ServiceDescriptor(
            typeof(PullRequestsSurfaceWiring),
            sp =>
            {
                var state = sp.GetRequiredService<TasksDesktopState>();
                var references = sp.GetRequiredService<ShellTaskReferences>();
                return new PullRequestsSurfaceWiring
                {
                    RepositoryScope = () => state.SelectedRepositoryAliases,
                    RepositoryAlias = state.RepositoryAliasFor,
                    RepositoryColour = state.RepositoryColourFor,
                    PullRequestTask = references.PullRequestTaskFor,
                    OpenTask = references.OpenTaskAsync,
                    OpenSession = sessionId => OpenSession(sp, sessionId),
                };
            },
            windowStateLifetime));

        services.Add(new ServiceDescriptor(
            typeof(InsightsSurfaceWiring),
            sp =>
            {
                var state = sp.GetRequiredService<TasksDesktopState>();
                return new InsightsSurfaceWiring
                {
                    RepositoryAliases = () => state.SelectedRepositoryAliases,
                    RepositoryColour = state.RepositoryColourFor,
                };
            },
            windowStateLifetime));

        // The Factory tab shows one repository: the window's anchor, the first chip taken,
        // and none while only the Brain is selected (local ADR 0094 §23).
        services.Add(new ServiceDescriptor(
            typeof(FactorySurfaceWiring),
            sp =>
            {
                var state = sp.GetRequiredService<TasksDesktopState>();
                // The four figures are read where Sessions and Repositories meet; the map sees
                // only the answers (local ADR 0094 §23).
                var reads = new ShellFactoryReads(
                    state.RepositoryAliasFor,
                    state.RegisteredRepository,
                    sp.GetService<IDeliveryRunSource>(),
                    sp.GetService<ISessionRepositoryResolver>(),
                    sp.GetService<IPullRequests>(),
                    sp.GetService<TimeProvider>());
                return reads.Fill(new FactorySurfaceWiring
                {
                    RepositoryAlias = () => BrainScope.Repositories(state.SelectedRepositoryAliases) is [var anchor, ..] ? anchor : null,
                });
            },
            windowStateLifetime));

        // The atlas draws the window's repository scope; a row or its card asks the
        // window to narrow it to one member, the plain press on that member's chip.
        services.Add(new ServiceDescriptor(
            typeof(AtlasSurfaceWiring),
            sp =>
            {
                var state = sp.GetRequiredService<TasksDesktopState>();
                return new AtlasSurfaceWiring
                {
                    RepositoryScope = () => state.SelectedRepositoryAliases,
                    ScopeTo = member =>
                    {
                        if (BrainScope.Is(member)) state.SetBrainFilter();
                        else state.SetRepositoryFilter(member);
                    },
                };
            },
            windowStateLifetime));

        services.Add(new ServiceDescriptor(
            typeof(NotificationsSurfaceWiring),
            sp =>
            {
                var state = sp.GetRequiredService<TasksDesktopState>();
                // Which repository a notification is about is worked out here, where the
                // Sessions, Tasks and Devbook vocabularies meet; the centre sees only the
                // answer. A port this head did not compose leaves its notifications to the
                // rules that need nothing from it.
                var repositories = new NotificationRepositories(
                    state.RepositoryAliasFor,
                    sp.GetService<IAgentSessionSource>(),
                    sp.GetService<ISessionRepositoryResolver>(),
                    taskId => !state.HasLoaded
                        ? TaskFiling.NotRead
                        : state.Rows.FirstOrDefault(row => row.Id == taskId) is { } row
                            ? TaskFiling.Under(row.PreviewRepoIds.FirstOrDefault())
                            : TaskFiling.NotHeld,
                    sp.GetService<IConnectedTargets>());
                return new NotificationsSurfaceWiring
                {
                    RepositoryScope = () => state.SelectedRepositoryAliases,
                    RepositoriesOf = repositories.ResolveAsync,
                    RepositoryColour = state.RepositoryColourFor,
                };
            },
            windowStateLifetime));

        services.Add(new ServiceDescriptor(
            typeof(ShellInboxCapture),
            sp => new ShellInboxCapture(
                sp.GetRequiredService<ICommandHandler<RunCapture.Command, Result<RunCapture.Response>>>(),
                sp.GetRequiredService<InboxDesktopState>(),
                sp.GetService<IToastChannel>()),
            windowStateLifetime));
        services.Add(new ServiceDescriptor(
            typeof(InboxSurfaceWiring),
            sp => sp.GetRequiredService<ShellInboxCapture>().Wiring(),
            windowStateLifetime));

        return services;
    }

    /// <summary>A pull request's session: the session list on that session, in this window. A
    /// list switched off is said out loud rather than forced open over a setting the reader
    /// chose.</summary>
    private static void OpenSession(IServiceProvider services, string sessionId)
    {
        if (!services.GetRequiredService<ISurfaceCatalog>().TryGet(SessionsSurfaceRegistration.SurfaceId, out _))
        {
            services.GetService<IToastChannel>()?.Publish(ToastMessage.Warning(
                "The sessions list is switched off, so this session cannot be opened here.",
                SessionsOffTestId));
            return;
        }

        services.GetRequiredService<ISurfaceNavigator>().Show(
            SessionsSurfaceRegistration.SurfaceId,
            new Dictionary<string, string>(StringComparer.Ordinal) { [SessionsSurfaceRegistration.SessionKey] = sessionId });
    }
}
