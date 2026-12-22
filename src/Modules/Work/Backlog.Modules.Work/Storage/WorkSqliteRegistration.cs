using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Tasks.Storage;

namespace Backlog.Modules.Work.Storage;

/// <summary>Work's stores in <c>backlog.db</c>: the tasks and the stored roadmap plan.</summary>
public static class WorkSqliteRegistration
{
    /// <summary>Where Work's tables are set up among the others: first, as its task store
    /// was the first one registered.</summary>
    public const int BootstrapOrder = 100;

    /// <summary>
    /// Registers the task repository, its read port, and the roadmap plan and its read port, each a singleton rooted at
    /// <paramref name="rootDirectory"/>, their tables' bootstrap, and the journalled kinds the change
    /// journal reads and restores them through.
    /// </summary>
    /// <remarks>
    /// The change signal is taken lazily through <c>GetService</c>, so registration order with
    /// <c>AddTasksModule()</c> does not matter. One plan instance answers every roadmap port, so the
    /// plan the module loads and the replica (local ADR 0088 §4) never follow two roots.
    /// </remarks>
    public static IServiceCollection AddWorkSqlite(this IServiceCollection services, Func<IServiceProvider, string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        services.AddSqliteBootstrap(new SqliteBootstrap(
            "work",
            BootstrapOrder,
            [SqliteTaskRepository.Schema, SqliteTaskRepository.JournalSchema, SqliteRoadmapPlanRepository.Schema, SqliteRoadmapPlanRepository.JournalSchema]));

        // The store behind the module's SignalledTaskRepository, which raises the change
        // signal after each write (local ADR 0085 §8): the adapter only stores.
        services.AddSingleton<ITaskRepository>(sp =>
            new SignalledTaskRepository(
                new RootedSqliteTaskRepository(
                    () => rootDirectory(sp),
                    // Resolved when a task ends rather than here, so a context whose answer
                    // handler writes tasks cannot make the two singletons wait on each other.
                    sp.GetService<NotificationPublishing>,
                    sp.GetService<ILogger<RootedSqliteTaskRepository>>()),
                sp.GetService<ITaskChangeSignal>()));

        // The read side beside it, over the same root: the Tasks queries project through it
        // and never load a task (local ADR 0085 §6). It raises nothing and writes nothing.
        services.AddSingleton<ITaskReads>(sp => new SqliteTaskReads(() => rootDirectory(sp)));

        services.AddSingleton(sp =>
            new RootedSqliteRoadmapPlanRepository(() => rootDirectory(sp), sp.GetService<TimeProvider>()));
        services.AddSingleton<IRoadmapPlanRepository>(sp => sp.GetRequiredService<RootedSqliteRoadmapPlanRepository>());
        services.AddSingleton<IRoadmapReplicaStore>(sp => sp.GetRequiredService<RootedSqliteRoadmapPlanRepository>());

        // The plan's read side beside it, over the same root: the Plans queries project through
        // it and never load the plan (local ADR 0085 §6).
        services.AddSingleton<IPlanReads>(sp => new SqlitePlanReads(() => rootDirectory(sp)));

        services.AddSingleton<SqliteJournalledKind>(sp => new TaskJournalledKind(sp.GetRequiredService<ITaskRepository>()));

        // A plan revision journalled before Tasks and Roadmap Planning merged into Work
        // (local ADR 0085 §4) keeps its old kind, and restores into the renamed table.
        services.AddSingleton<SqliteJournalledKind>(PlanJournalledKind);

        return services;
    }

    /// <summary>The stored roadmap plan as the change journal restores it: its prior
    /// document back verbatim. It has no tombstone, so a plan the change set created
    /// stays.</summary>
    public static SqliteJournalledKind PlanJournalledKind { get; } = new SqliteDocumentTableKind(
        [SqliteRoadmapPlanRepository.JournalKind, SqliteRoadmapPlanRepository.LegacyJournalKind],
        "work_plan",
        SqliteRoadmapPlanRepository.Schema,
        SqliteRoadmapPlanRepository.JournalSchema,
        hasCreatedAt: false,
        untitled: "Roadmap plan");
}
