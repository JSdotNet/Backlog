using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Goals.Adapters.Sqlite;

/// <summary>Goals' stores in <c>backlog.db</c> (local ADR 0035): the goals and the
/// impediments.</summary>
public static class GoalsSqliteRegistration
{
    /// <summary>Where Goals' tables are set up among the others: after Work's.</summary>
    public const int BootstrapOrder = 200;

    /// <summary>
    /// Registers the goals and the impediments, each a singleton rooted at
    /// <paramref name="rootDirectory"/> whose one instance answers both the module's port
    /// and the replica port — the row is also the document that travels — their tables'
    /// bootstrap, and the journalled kinds the change journal restores them through.
    /// <para>
    /// The retired progress_series table stays in the file unread: local ADR 0006 adds and
    /// never drops (ADR 0035, Consequences).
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

        services.AddSingleton(sp =>
            new RootedSqliteImpedimentRepository(() => rootDirectory(sp), sp.GetService<TimeProvider>()));
        services.AddSingleton<IImpedimentRepository>(sp => sp.GetRequiredService<RootedSqliteImpedimentRepository>());
        services.AddSingleton<IImpedimentReplicaStore>(sp => sp.GetRequiredService<RootedSqliteImpedimentRepository>());

        services.AddSingleton(GoalJournalledKind);
        services.AddSingleton(ImpedimentJournalledKind);

        return services;
    }

    /// <summary>A goal as the change journal restores it: its prior document verbatim,
    /// and one the change set created tombstoned, conditional on the stamp checked.</summary>
    public static SqliteJournalledKind GoalJournalledKind { get; } = new SqliteDocumentTableKind(
        ["goal"],
        "goals_goals",
        SqliteGoalRepository.Schema,
        SqliteGoalRepository.JournalSchema,
        hasCreatedAt: true,
        tombstone: (request, id, cancellationToken) =>
            new SqliteGoalRepository(request.RootDirectory, request.Time).TombstoneAsync(id, request.Held, cancellationToken));

    /// <summary>An impediment as the change journal restores it: its prior document
    /// verbatim. It has no tombstone, so one the change set created stays.</summary>
    public static SqliteJournalledKind ImpedimentJournalledKind { get; } = new SqliteDocumentTableKind(
        ["impediment"],
        "goals_impediments",
        SqliteImpedimentRepository.Schema,
        SqliteImpedimentRepository.JournalSchema,
        hasCreatedAt: true);
}
