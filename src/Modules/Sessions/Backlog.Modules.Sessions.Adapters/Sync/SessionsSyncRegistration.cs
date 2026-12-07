using Backlog.Modules.Sessions.Abstractions;
using Backlog.Modules.Sync.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Tasks.Services;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Backlog.Modules.Sessions.Adapters.Sync;

/// <summary>Sessions' half of the session exchange (local ADR 0078): what a head that composes
/// the session readers registers beside <c>AddSessionSyncClient</c>.</summary>
public static class SessionsSyncRegistration
{
    /// <summary>
    /// The key the replicated session source is registered under.
    /// <para>
    /// Its value never has to agree with anything: the composite that merges the
    /// sources asks for <c>KeyedService.AnyKey</c>, so every contributor is
    /// collected whatever it called itself. What the key <em>does</em> is keep this
    /// registration out of the unkeyed <see cref="IAgentSessionSource"/> slot the
    /// composite occupies — two unkeyed registrations would make the last one win and
    /// one of the two halves of the list vanish silently, and a composite that
    /// enumerated the unkeyed registrations would enumerate itself.
    /// </para>
    /// </summary>
    private const string ReplicatedSessionSourceKey = "sync.replicated";

    /// <summary>The key the replicated activity source is registered under, on
    /// the same terms as <see cref="ReplicatedSessionSourceKey"/>: its own slot
    /// beside the unkeyed <see cref="IAgentActivitySource"/> the composite
    /// occupies, and a value nothing else has to agree with.</summary>
    private const string ReplicatedActivitySourceKey = "sync.replicated-activity";

    /// <summary>Where <see cref="AddSessionsSync"/> puts the records pulled from the owner's
    /// feed, inside the folder it is given — the folder <c>AddSessionSyncStores</c> keeps the
    /// exchange's progress in.</summary>
    private const string ReplicatedSessionsFileName = "replicated-sessions.json";

    /// <summary>
    /// Registers <see cref="SessionReplication"/> behind <see cref="ISessionReplication"/>, the
    /// store it keeps the pulled records in, the two sources that answer with what other
    /// environments reported, and the pane's <see cref="ISessionRecordPublisher"/> over Sync's
    /// <see cref="ISessionSyncTrigger"/>. <c>TryAdd</c> throughout, so a host or a test that has
    /// already chosen its own keeps it.
    /// <para>
    /// The store is a file on every platform: nothing in it is a secret, and a store that forgot
    /// its records when the process ended would lose every record the cursor had already moved
    /// past.
    /// </para>
    /// <para>
    /// <see cref="IRepositoryDirectory"/> is asked for with <c>GetService</c> and its absence is an
    /// ordinary arrangement: a head that has not composed Work's adapters is a head where no
    /// repository has an alias yet, and a session record then carries the <c>owner/name</c> the
    /// agent recorded.
    /// </para>
    /// </summary>
    /// <param name="folderPath">The per-user, per-installation folder the host hands
    /// <c>AddSessionSyncStores</c>. Never the workspace root, which a file-sync product may carry
    /// to the other machine.</param>
    public static IServiceCollection AddSessionsSync(this IServiceCollection services, string folderPath)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);

        // The store measures its retention against a clock; a host that composed no
        // other clock gets the system one, and one that did keeps its own.
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IReplicatedSessionStore>(
            provider => new FileReplicatedSessionStore(
                Path.Combine(folderPath, ReplicatedSessionsFileName),
                provider.GetRequiredService<TimeProvider>()));

        // Optional by construction: no directory means no aliases, and no aliases means
        // the recorded owner/name travels.
        services.TryAddSingleton<ISessionRepositoryAliases>(
            sp => new RepositoryDirectorySessionAliases(sp.GetService<IRepositoryDirectory>()));

        // Transient, like the exchange that asks for it: it holds nothing of its own. Its
        // IAgentActivitySource is optional, filled from the unkeyed registration when a host
        // made one — AddAgentActivitySource()'s composite — and left null when it did not, so a
        // head without transcripts still pushes its records. The composite is acceptable there
        // even though it also answers with what other machines reported: the push filters
        // activity on Origin == Local, the same rule it applies to the sessions themselves.
        services.TryAddTransient<ISessionReplication, SessionReplication>();

        // The read side, contributed to the merged source rather than registered as the
        // source; the composite that collects it is AddAgentSessionSource()'s, and the two
        // calls may be made in either order because both resolve lazily.
        services.TryAddKeyedSingleton<IAgentSessionSource, ReplicatedAgentSessionSource>(ReplicatedSessionSourceKey);

        // And its twin for the activity port, on identical terms: keyed, so it contributes
        // to AddAgentActivitySource()'s composite rather than replacing the local reader.
        services.TryAddKeyedSingleton<IAgentActivitySource, ReplicatedAgentActivitySource>(ReplicatedActivitySourceKey);

        // What the Sessions pane's update button asks once this machine's records are
        // amended: send them all again. Contributed only where sync is composed, so the
        // records themselves never depend on it.
        services.TryAddSingleton<ISessionRecordPublisher>(
            sp => new SessionRecordPublisher(sp.GetService<ISessionSyncTrigger>()));

        return services;
    }
}
