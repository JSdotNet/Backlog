using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.SharedKernel.Changes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Backlog.Infrastructure.Sqlite;

/// <summary>
/// What <c>backlog.db</c> shares across the contexts whose tables it holds, registered in
/// one place both desktop heads reach through their shared composition: the change
/// journal and the bootstrap runner. Each context's stores are registered by its own
/// adapter (local ADR 0074 §2), against the same root.
/// </summary>
public static class SqliteRegistration
{
    /// <summary>
    /// Registers the change journal's read side, its restore and the journal port a JSON
    /// file store records through (local ADR 0071 §2 and §4), the journal's own bootstrap,
    /// the runner over every registered <see cref="SqliteBootstrap"/> and the worker the
    /// hosts start it with — each a singleton following <paramref name="rootDirectory"/>.
    /// <para>
    /// The root is asked per call rather than fixed here, because somebody can move their
    /// backlog while the app is open and the database follows the folder. It arrives as a
    /// delegate over the provider because this project may not see the workspace settings
    /// that know it.
    /// </para>
    /// <para>
    /// The journal reads and restores each document kind through the
    /// <see cref="SqliteJournalledKind"/> its owner registered, and the kinds kept outside
    /// this file through their <see cref="IJournalledDocumentStore"/> — both resolved per
    /// call, so the order the hosts register them in does not matter.
    /// </para>
    /// </summary>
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

        // Restoring a change set (local ADR 0071 §4): a later save the person makes. The
        // kinds kept outside this file — devbook subject states, remarks — go back through
        // the stores that keep them.
        services.AddSingleton<IChangeRestore>(sp =>
            new RootedSqliteChangeRestore(
                () => rootDirectory(sp),
                sp.GetServices<SqliteJournalledKind>,
                sp.GetServices<IJournalledDocumentStore>));

        // The journal port a JSON file store records its revisions through before it
        // writes (local ADR 0071 §2), into the same tables the triggers fill.
        services.AddSingleton<IDocumentRevisionJournal>(sp =>
            new SqliteDocumentJournal(() => rootDirectory(sp)));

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
