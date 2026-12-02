using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Modules.Work.Plans;
using Backlog.Modules.Work.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Backlog.Modules.Work.Adapters.Sqlite;

/// <summary>Work's stores in <c>backlog.db</c>: the tasks and the stored roadmap plan.</summary>
public static class WorkSqliteRegistration
{
    /// <summary>Where Work's tables are set up among the others: first, as its task store
    /// was the first one registered.</summary>
    public const int BootstrapOrder = 100;

    /// <summary>
    /// Registers the task repository and the roadmap plan, each a singleton rooted at
    /// <paramref name="rootDirectory"/>, their tables' bootstrap, and the journalled kinds
    /// the change journal reads and restores them through.
    /// <para>
    /// The task repository takes the module's change signal lazily, through
    /// <c>GetService</c>, so whether <c>AddTasksModule()</c> comes before or after this
    /// call does not matter. The signal is what lets the sync loop push an edit seconds
    /// after it is saved rather than on its five-minute tick.
    /// </para>
    /// <para>
    /// One instance behind every port the roadmap row answers: it is both the plan the
    /// module loads and the document that travels to the person's other devices (local
    /// ADR 0018), so the two ports can never follow two different roots.
    /// </para>
    /// </summary>
    public static IServiceCollection AddWorkSqlite(this IServiceCollection services, Func<IServiceProvider, string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        services.AddSqliteBootstrap(new SqliteBootstrap(
            "work",
            BootstrapOrder,
            [SqliteTaskRepository.Schema, SqliteTaskRepository.JournalSchema, SqliteRoadmapPlanRepository.Schema, SqliteRoadmapPlanRepository.JournalSchema]));

        services.AddSingleton<ITaskRepository>(sp =>
            new RootedSqliteTaskRepository(
                () => rootDirectory(sp),
                sp.GetService<ITaskChangeSignal>(),
                // Resolved when a task ends rather than here, so a context whose answer
                // handler writes tasks cannot make the two singletons wait on each other.
                sp.GetService<INotifications>,
                sp.GetService<ILogger<RootedSqliteTaskRepository>>()));

        services.AddSingleton(sp =>
            new RootedSqliteRoadmapPlanRepository(() => rootDirectory(sp), sp.GetService<TimeProvider>()));
        services.AddSingleton<IRoadmapPlanRepository>(sp => sp.GetRequiredService<RootedSqliteRoadmapPlanRepository>());
        services.AddSingleton<IRoadmapReplicaStore>(sp => sp.GetRequiredService<RootedSqliteRoadmapPlanRepository>());

        services.AddSingleton<SqliteJournalledKind>(sp => new TaskJournalledKind(sp.GetRequiredService<ITaskRepository>()));

        // A plan revision journalled before Tasks and Roadmap Planning merged into Work
        // (local ADR 0073 §10) keeps its old kind, and restores into the renamed table.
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
