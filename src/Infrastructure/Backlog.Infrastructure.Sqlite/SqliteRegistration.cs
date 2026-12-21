using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Backlog.Infrastructure.Sqlite;

/// <summary>
/// What <c>backlog.db</c> shares across the contexts whose tables it holds, registered in
/// one place both desktop heads reach through their shared composition: the change
/// journal, the bootstrap runner and the unit of work. Each context's stores are registered by its own
/// adapter (local ADR 0085 §8), against the same root.
/// </summary>
public static class SqliteRegistration
{
    /// <summary>
    /// Registers the change journal's read side, its restore and the journal port a JSON
    /// file store records through (local ADR 0086 §7 and §9), the journal's own bootstrap,
    /// the runner over every registered <see cref="SqliteBootstrap"/>, the worker the
    /// hosts start it with, the <see cref="IUnitOfWorkFactory"/> the handler pipeline begins a
    /// command's <see cref="SqliteUnitOfWork"/> through, and the outbox's <see cref="OutboxWriter"/> and
    /// <see cref="OutboxDispatcher"/> — each a singleton following <paramref name="rootDirectory"/>.
    /// The registered kinds are resolved per call, so registration order does not matter.
    /// </summary>
    /// <remarks>The root is read per call, as the backlog can move while the app is open;
    /// a delegate, as this project may not see the workspace settings that know it.</remarks>
    public static IServiceCollection AddSqlite(this IServiceCollection services, Func<IServiceProvider, string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        services.AddSqliteBootstrap(new SqliteBootstrap("journal", SqliteBootstrap.JournalOrder, [SqliteChangeSets.Schema, SqliteJournal.Schema]));
        services.AddSingleton(sp => new SqliteBootstrapRunner(sp.GetServices<SqliteBootstrap>()));
        services.AddSingleton(sp => new SqliteBootstrapWorker(
            sp.GetRequiredService<SqliteBootstrapRunner>(),
            () => rootDirectory(sp),
            sp.GetService<ILogger<SqliteBootstrapWorker>>()));

        services.AddSingleton<IChangeJournal>(sp =>
            new RootedSqliteChangeJournal(() => rootDirectory(sp), sp.GetServices<SqliteJournalledKind>));

        // Restoring a change set (local ADR 0086 §9): a later save the person makes. The
        // kinds kept outside this file — devbook subject states, remarks — go back through
        // the stores that keep them.
        services.AddSingleton<IChangeRestore>(sp =>
            new RootedSqliteChangeRestore(
                () => rootDirectory(sp),
                sp.GetServices<SqliteJournalledKind>,
                sp.GetServices<IJournalledDocumentStore>));

        // The journal port a JSON file store records its revisions through before it
        // writes (local ADR 0086 §7), into the same tables the triggers fill.
        services.AddSingleton<IDocumentRevisionJournal>(sp =>
            new SqliteDocumentJournal(() => rootDirectory(sp)));

        // One connection and one transaction per command, begun by the handler pipeline's
        // unit-of-work step (local ADR 0086 §5), over the file the root names when it begins.
        services.AddSingleton<IUnitOfWorkFactory>(sp => new SqliteUnitOfWorkFactory(
            () => SqliteDatabaseFile.PathFor(rootDirectory(sp)),
            sp.GetService<ILogger<SqliteUnitOfWork>>()));

        // The outbox of a [Durable] event handler (local ADR 0086 §6): its row written in the
        // command's transaction, and the dispatcher the heads start, which runs the rows after the
        // commit. With no durable handler registered the dispatcher starts nothing and the table is
        // never created.
        services.AddSingleton<OutboxWake>();
        services.AddSingleton(sp => new OutboxWriter(
            () => SqliteDatabaseFile.PathFor(rootDirectory(sp)),
            sp.GetRequiredService<OutboxWake>(),
            sp.GetService<TimeProvider>()));
        services.AddSingleton<IOutboxWriter>(sp => sp.GetRequiredService<OutboxWriter>());
        services.AddSingleton(sp => new OutboxDispatcher(
            sp.GetServices<DurableHandler>(),
            sp.GetRequiredService<OutboxWriter>(),
            sp.GetRequiredService<OutboxWake>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<OutboxDispatcher>>()));

        return services;
    }

    /// <summary>Registers one owner's setup for the <see cref="SqliteBootstrapRunner"/>.</summary>
    public static IServiceCollection AddSqliteBootstrap(this IServiceCollection services, SqliteBootstrap bootstrap)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(bootstrap);

        services.AddSingleton(bootstrap);
        return services;
    }
}
