using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Work.Goals;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.Goals.Storage;

/// <summary>Work's goal stores in <c>backlog.db</c> (local ADR 0097, ADR 0097): the goals and the
/// impediments.</summary>
public static class GoalsSqliteRegistration
{
    /// <summary>Where the goal tables, work_goal and work_impediment, are set up among the others: after the tasks'.</summary>
    public const int BootstrapOrder = 200;

    /// <summary>
    /// Registers the goals and the impediments, each a singleton rooted at
    /// <paramref name="rootDirectory"/> whose one instance answers both the module's port
    /// and the replica port — the row is also the document that travels — beside it the read
    /// port the queries project through, over the same root (local ADR 0085 §6), their tables'
    /// bootstrap, and the journalled kinds the change journal restores them through.
    /// <para>
    /// The retired progress_series table stays in the file unread: local ADR 0086 §4 adds and
    /// never drops (ADR 0097, Consequences).
    /// </para>
    /// </summary>
    public static IServiceCollection AddGoalsSqlite(this IServiceCollection services, Func<IServiceProvider, string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        services.AddSqliteBootstrap(new SqliteBootstrap(
            "goals",
            BootstrapOrder,
            [SqliteGoalRepository.Schema, SqliteGoalRepository.JournalSchema, SqliteImpedimentRepository.Schema, SqliteImpedimentRepository.JournalSchema]));

        services.AddSingleton(sp =>
            new RootedSqliteGoalRepository(() => rootDirectory(sp), sp.GetService<TimeProvider>()));
        services.AddSingleton<IGoalRepository>(sp => sp.GetRequiredService<RootedSqliteGoalRepository>());
        services.AddSingleton<IGoalReplicaStore>(sp => sp.GetRequiredService<RootedSqliteGoalRepository>());
        services.AddSingleton<IGoalReads>(sp => new SqliteGoalReads(() => rootDirectory(sp)));

        services.AddSingleton(sp =>
            new RootedSqliteImpedimentRepository(() => rootDirectory(sp), sp.GetService<TimeProvider>()));
        services.AddSingleton<IImpedimentRepository>(sp => sp.GetRequiredService<RootedSqliteImpedimentRepository>());
        services.AddSingleton<IImpedimentReplicaStore>(sp => sp.GetRequiredService<RootedSqliteImpedimentRepository>());
        services.AddSingleton<IImpedimentReads>(sp => new SqliteImpedimentReads(() => rootDirectory(sp)));

        services.AddSingleton(GoalJournalledKind);
        services.AddSingleton(ImpedimentJournalledKind);

        return services;
    }

    /// <summary>A goal as the change journal restores it: its prior document verbatim,
    /// and one the change set created tombstoned, conditional on the stamp checked.</summary>
    public static SqliteJournalledKind GoalJournalledKind { get; } = new SqliteDocumentTableKind(
        ["goal"],
        "work_goal",
        SqliteGoalRepository.Schema,
        SqliteGoalRepository.JournalSchema,
        hasCreatedAt: true,
        tombstone: (request, id, cancellationToken) =>
            new SqliteGoalRepository(request.RootDirectory, request.Time).TombstoneAsync(id, request.Held, cancellationToken));

    /// <summary>An impediment as the change journal restores it: its prior document
    /// verbatim. It has no tombstone, so one the change set created stays.</summary>
    public static SqliteJournalledKind ImpedimentJournalledKind { get; } = new SqliteDocumentTableKind(
        ["impediment"],
        "work_impediment",
        SqliteImpedimentRepository.Schema,
        SqliteImpedimentRepository.JournalSchema,
        hasCreatedAt: true);
}
