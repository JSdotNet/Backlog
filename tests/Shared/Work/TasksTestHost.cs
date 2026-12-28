using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Infrastructure.GitHub;
using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Work.UI.Tasks;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Tasks.Extensions;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Contracts.Plans;
using Backlog.Modules.Work.Contracts.Plans.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Plans.Services;
using Backlog.Modules.Work.Plans.Extensions;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;
using Backlog.Modules.Work.Tasks.Storage;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Work.FileSystem;

namespace Backlog.Tests;

/// <summary>
/// Composes the Tasks module the way a host does, so these tests drive the
/// desktop through the real use cases rather than a stand-in for them.
/// <para>
/// The desktop project itself can no longer see the module implementation — it
/// only knows the commands and queries in Work.Contracts — but a test is a host, and wiring
/// the handlers to a real file store is exactly what makes these tests worth
/// having.
/// </para>
/// </summary>
internal static class TasksTestHost
{
    /// <summary>The task store, as every head registers it.</summary>
    public static ITaskRepository RepositoryFor(WorkspaceSettingsStore store) =>
        new RootedSqliteTaskRepository(() => store.RootDirectory);

    public static ModuleTasks EntriesFor(WorkspaceSettingsStore store) =>
        EntriesFor(RepositoryFor(store));

    /// <summary>
    /// The module's use cases over one repository.
    /// <para>
    /// The provider composing them is deliberately not disposed and not held: the
    /// handlers it builds are the return value, they outlive this call by
    /// definition, and disposing the provider would take them with it. Nothing it
    /// creates owns a thread, a timer, or a handle — the repository it is handed
    /// was constructed outside and opens its SQLite connection per call — so a
    /// rooted provider here costs the test process a few objects until it exits
    /// and nothing else. Contrast <c>TasksDesktopState</c>, which does arm
    /// timers and is disposed by every harness that builds one.
    /// </para>
    /// </summary>
    /// <param name="repositories">The repository registry the use cases ask; one
    /// that forgets every registration when none is given.</param>
    /// <param name="reads">The read port the queries project through; by default the SQLite one over
    /// the database <paramref name="repository"/> writes, which is what a host composes.</param>
    /// <param name="changes">The process-wide notice the use cases raise; one of their own when none is given.</param>
    public static ModuleTasks EntriesFor(
        ITaskRepository repository,
        IRepositoryDirectory? repositories = null,
        ITaskReads? reads = null,
        TaskChangeNotice? changes = null) =>
        new(new ServiceCollection()
            .AddUnitOfWork(repository)
            .AddSingleton(repository)
            .AddSingleton(reads ?? ReadsOver(repository))
            .AddSingleton(repositories ?? new NoRepositoryDirectory())
            .AddSingleton(changes ?? new TaskChangeNotice())
            .AddTasksModule()
            .BuildServiceProvider());

    /// <summary>The transaction each command runs in, as every head composes it; none over
    /// another kind of store.</summary>
    private static IServiceCollection AddUnitOfWork(this IServiceCollection services, ITaskRepository repository) =>
        repository is RootedSqliteTaskRepository rooted
            ? services.AddSingleton<IUnitOfWorkFactory>(new SqliteUnitOfWorkFactory(() => rooted.DatabasePath))
            : services;

    /// <summary>The read port over the workspace's database, as every head composes it beside the repository.</summary>
    public static ITaskReads ReadsFor(WorkspaceSettingsStore store) =>
        new SqliteTaskReads(() => store.RootDirectory);

    /// <summary>
    /// The SQLite read port over the database a SQLite repository writes, following its root as it
    /// moves. A repository of another kind has no database to read, so a test that composes one
    /// passes its own <see cref="ITaskReads"/>.
    /// </summary>
    public static ITaskReads ReadsOver(ITaskRepository repository) =>
        repository switch
        {
            RootedSqliteTaskRepository rooted => new SqliteTaskReads(() => Path.GetDirectoryName(rooted.DatabasePath)!),
            SqliteTaskRepository sqlite => new SqliteTaskReads(() => Path.GetDirectoryName(sqlite.DatabasePath)!),
            var other => throw new ArgumentException(
                $"A {other.GetType().Name} has no database for the queries to read; pass the ITaskReads the test reads through.",
                nameof(repository)),
        };

    /// <summary>
    /// Tasks' store port over a workspace settings file. The two are
    /// composed by a host, and a test is a host.
    /// </summary>
    public static ITaskStore TaskStoreFor(WorkspaceSettingsStore settings) =>
        new WorkspaceTaskStore(settings);

    /// <summary>
    /// Roadmap Planning composed the way a host composes it: the module's own use
    /// cases over the stored plan document, in the same <c>backlog.db</c> under the
    /// same storage root the backlog uses.
    /// <para>
    /// A real plan in a real store rather than a stub, for the same reason the backlog
    /// gets one — the band's whole job is to draw what was stored, and a stub that
    /// returns a fixture would make every test about the band pass whether the
    /// storage worked or not. A test that wants an empty plan simply does not write
    /// one.
    /// </para>
    /// <para>
    /// The provider is rooted rather than disposed, for the reason
    /// <see cref="EntriesFor(ITaskRepository)"/> gives.
    /// </para>
    /// </summary>
    public static PlanCalls PlanningFor(WorkspaceSettingsStore store) =>
        PlanningFor(store, new SevenPointsAWeek());

    /// <summary>The same plan, placing by the pace
    /// <paramref name="pace"/> keeps, measured from <paramref name="finished"/> as of
    /// <paramref name="clock"/> — for a host whose pace control and plan must read one
    /// pace.</summary>
    public static PlanCalls PlanningFor(
        WorkspaceSettingsStore store,
        IPlanningVelocitySettings pace,
        IRoadmapCompletedWork? finished = null,
        TimeProvider? clock = null) =>
        new(new ServiceCollection()
            .AddSingleton<IRoadmapPlanRepository>(
                new RootedSqliteRoadmapPlanRepository(() => store.RootDirectory))
            // Import places a window by the reader's pace, read from settings and
            // finished work a host answers through the cross-context adapters; seven
            // points a week, typed, with nothing finished is the pace of nobody having
            // chosen one.
            .AddSingleton(pace)
            .AddSingleton(finished ?? new NothingFinished())
            .AddSingleton(clock ?? TimeProvider.System)
            // Import lays an item out over the work it gathers, read the way the band
            // reads it: the real gathering over the backlog under the same root.
            .AddSingleton<IRoadmapItemRollup>(
                new Backlog.Modules.Work.FileSystem.RoadmapItemRollupService(EntriesFor(store), () => store.RootDirectory))
            .AddSingleton<IPlanReads>(new SqlitePlanReads(() => store.RootDirectory))
            .AddRoadmapModule()
            .BuildServiceProvider());

    /// <summary>
    /// The reader's paces as the roadmap reads them: the module's own service over a
    /// real pace file, with the finished work and the clock the test chooses.
    /// </summary>
    public static IPlanningPace PaceFor(
        PlanningVelocitySettingsStore paceFile,
        IRoadmapCompletedWork finished,
        TimeProvider clock) =>
        new ServiceCollection()
            .AddSingleton<IPlanningVelocitySettings>(new Backlog.Modules.Work.FileSystem.PlanningVelocitySource(paceFile))
            .AddSingleton(finished)
            .AddSingleton(clock)
            .AddRoadmapModule()
            .BuildServiceProvider()
            .GetRequiredService<IPlanningPace>();

    /// <summary>The pace of nobody having chosen one — seven points a week, typed, with
    /// nothing finished — for a host that renders the roadmap but is not about its
    /// pace.</summary>
    public static IPlanningPace UntouchedPace() =>
        new ServiceCollection()
            .AddSingleton<IPlanningVelocitySettings>(new SevenPointsAWeek())
            .AddSingleton<IRoadmapCompletedWork>(new NothingFinished())
            .AddRoadmapModule()
            .BuildServiceProvider()
            .GetRequiredService<IPlanningPace>();

    /// <summary>
    /// The imported plans the roadmap shelf offers, read by the real adapter from the
    /// backlog under the same storage root, with no repositories configured.
    /// </summary>
    public static IImportedPlanSource ImportedPlansFor(WorkspaceSettingsStore store) =>
        new Backlog.Modules.Work.Services.ImportedPlanSource(EntriesFor(store), new NoRepositoryDirectory());

    /// <summary>The roadmap's change signal with no task write behind it: a band
    /// under test reloads only when the test raises it.</summary>
    public static Backlog.Modules.Work.Services.RoadmapWorkChanges WorkChanges() => new();

    public static TasksDesktopState StateFor(
        WorkspaceSettingsStore store,
        GitHubIntegration gitHub,
        TasksCopilotCli? copilot = null,
        IRoadmapTagSource? roadmapTags = null,
        IToastChannel? toasts = null,
        TimeProvider? clock = null,
        TaskStoreCalls? storeCalls = null,
        IDevbookReferenceResolver? devbookReferences = null,
        LinkedTaskSources? linkedSources = null,
        ILinkedSessionStates? sessionStates = null,
        IShowArchivedRepositories? showArchived = null,
        IMyDayPreferences? myDayPreferences = null,
        ILinkedPullRequestStates? pullRequestStates = null,
        IPullRequestFinishMemory? finishMemory = null,
        TaskChangeNotice? taskWrites = null,
        PendingEdits? pendingEdits = null)
    {
        var entries = EntriesFor(RepositoryFor(store), changes: taskWrites);
        return new(TaskStoreFor(store), (storeCalls?.Watch(entries) ?? entries).DesktopHandlers(), gitHub, copilot, roadmapTags, toasts, timeProvider: clock, devbookReferences: devbookReferences, linkedSources: linkedSources, sessionStates: sessionStates, showArchived: showArchived, myDayPreferences: myDayPreferences, pullRequestStates: pullRequestStates ?? PullRequestStatesOver(gitHub, clock), finishMemory: finishMemory, taskWrites: taskWrites, pendingEdits: pendingEdits);
    }

    /// <summary>
    /// Tasks' pull-request port the way the hosts compose it (local ADR 0102 §11): the
    /// adapter over Repositories' real module, over the GitHub source, over
    /// <paramref name="gitHub"/> — so what a test's client says GitHub holds is what the
    /// task row reads, through the one cache, on <paramref name="clock"/>.
    /// </summary>
    public static ILinkedPullRequestStates PullRequestStatesOver(GitHubIntegration gitHub, TimeProvider? clock = null, ISettledPullRequestStore? settled = null) =>
        new Backlog.Modules.Work.FileSystem.LinkedPullRequestStates(RepositoriesChain.For(gitHub, clock, settled));

    /// <summary>Waits on <see cref="TasksDesktopState.Changed"/> for what a moved
    /// clock set off. The timer fires on the thread that moved it, but the save
    /// it starts goes to the store and comes back on its own.</summary>
    public static async Task UntilAsync(TasksDesktopState state, Func<bool> condition)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnChanged()
        {
            if (condition()) reached.TrySetResult();
        }

        state.Changed += OnChanged;
        try
        {
            if (condition()) return;
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            state.Changed -= OnChanged;
        }
    }

    /// <summary>
    /// The notification channel a screen publishes on and MainLayout's tray reads
    /// back, registered the way an application host registers it.
    /// <para>
    /// Any test that renders <c>TasksPane</c> or <c>Home</c> needs it: both take a
    /// hard <c>@inject IToastChannel</c>, because a screen that silently lost the
    /// only feedback a reader gets is worse than one that fails to construct.
    /// The concrete type is registered as well as the interface so a test can read
    /// <c>Visible</c> back without casting.
    /// </para>
    /// </summary>
    public static void AddToastChannel(IServiceCollection services)
    {
        services.AddSingleton<ToastChannel>();
        services.AddSingleton<IToastChannel>(sp => sp.GetRequiredService<ToastChannel>());
    }

    /// <summary>
    /// The repository directory a test host stands in with: it knows nothing and
    /// registers nothing.
    /// <para>
    /// A workspace with no configured repositories is the state these tests are
    /// actually in — none of them wires the Repositories screen — and under it an
    /// imported <c>repo:</c> name simply stays as written, which is what every
    /// existing assertion about entry text expects. The real settings-backed
    /// directory is asserted on directly in
    /// <c>TasksRepositoryDirectoryTests</c>, and Import's use of it in
    /// <c>ImportPlanTests</c>; standing one up here would only put a temporary
    /// settings file behind every unrelated pane test.
    /// </para>
    /// </summary>
    /// <summary>
    /// A registry with nothing configured, which is the first-run state and the
    /// state every test here wants: none of them is about repository resolution,
    /// and a name that resolves to nothing is stored exactly as it was typed.
    /// </summary>
    private sealed class SevenPointsAWeek : IPlanningVelocitySettings
    {
        public event Action? Changed { add { } remove { } }

        public decimal Manual(string? repository = null) => 7;

        public PaceSource Source(string? repository = null) => PaceSource.Manual;

        public string? SetManual(string? typed, string? repository = null) => null;

        public string? Choose(PaceSource source, string? repository = null) => null;

        public string? SetOwn(string? typed, string? repository = null) => null;
    }

    private sealed class NothingFinished : IRoadmapCompletedWork
    {
        public IReadOnlyList<string> Repositories => [];

        public Task<IReadOnlyList<CompletedEffortDto>> CompletedSinceAsync(
            DateOnly since,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CompletedEffortDto>>([]);
    }

    private sealed class NoRepositoryDirectory : IRepositoryDirectory
    {
        public IReadOnlyList<TasksRepositoryRef> Repositories => [];

        public TasksRepositoryRef? Resolve(string name) => null;

        /// <summary>Answers the way the real adapter answers a bare name — owner
        /// and name standing in as the alias — so the <c>Id</c> it hands back is
        /// the same <c>name/name</c> placeholder Settings would show. It forgets
        /// immediately, which is the one thing it is for.</summary>
        public Result<TasksRepositoryRef> Register(string name) => new TasksRepositoryRef(name, name, name);
    }
}
