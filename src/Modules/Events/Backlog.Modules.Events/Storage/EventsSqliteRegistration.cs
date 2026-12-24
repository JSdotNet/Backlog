using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.SharedKernel.Changes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Events.Storage;

/// <summary>Events' stores in <c>backlog.db</c> (local ADR 0101 §2): the knowledge
/// events and the event series.</summary>
public static class EventsSqliteRegistration
{
    /// <summary>Where Events' tables are set up among the others: after
    /// Notifications'.</summary>
    public const int BootstrapOrder = 500;

    /// <summary>Registers the knowledge events and the event series, one row per document
    /// in events_knowledge_events and events_series, each its own table under its own
    /// stamp. The same instance answers the replication port beside each repository, and the
    /// events' read port beside theirs, so
    /// the knowledge event exchange reads and writes the rows the module does. Also their
    /// tables' bootstrap, and the journalled kind the change journal restores a knowledge
    /// event through.</summary>
    public static IServiceCollection AddEventsSqlite(this IServiceCollection services, Func<IServiceProvider, string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        services.AddSqliteBootstrap(new SqliteBootstrap(
            "events",
            BootstrapOrder,
            [SqliteKnowledgeEventRepository.Schema, SqliteKnowledgeEventRepository.JournalSchema, SqliteEventSeriesRepository.Schema]));

        services.AddSingleton(sp => new RootedSqliteKnowledgeEventRepository(() => rootDirectory(sp)));
        services.AddSingleton<IKnowledgeEventRepository>(sp => sp.GetRequiredService<RootedSqliteKnowledgeEventRepository>());
        services.AddSingleton<IKnowledgeEventReplicaStore>(sp => sp.GetRequiredService<RootedSqliteKnowledgeEventRepository>());
        services.AddSingleton<IKnowledgeEventReads>(sp => sp.GetRequiredService<RootedSqliteKnowledgeEventRepository>());
        services.AddSingleton(sp => new RootedSqliteEventSeriesRepository(() => rootDirectory(sp)));
        services.AddSingleton<IEventSeriesRepository>(sp => sp.GetRequiredService<RootedSqliteEventSeriesRepository>());
        services.AddSingleton<IEventSeriesReplicaStore>(sp => sp.GetRequiredService<RootedSqliteEventSeriesRepository>());
        services.AddSingleton<IEventSeriesReads>(sp => sp.GetRequiredService<RootedSqliteEventSeriesRepository>());

        services.AddSingleton<SqliteJournalledKind>(new KnowledgeEventJournalledKind());

        return services;
    }
}

/// <summary>
/// A knowledge event as the change journal restores it (local ADR 0086 §9): through its
/// own repository, and one the change set added removed, its tombstone travelling as any
/// removal does.
/// </summary>
public sealed class KnowledgeEventJournalledKind : SqliteJournalledKind
{
    private const string Table = "events_knowledge_events";

    public override IReadOnlyCollection<string> Kinds { get; } = [SqliteKnowledgeEventRepository.KnowledgeEventKind];

    public override Task<string?> HeldStampAsync(SqliteConnection connection, string id, CancellationToken cancellationToken) =>
        UpdatedAtAsync(connection, Table, id, cancellationToken);

    public override async Task<RestoreStep> PlanAsync(
        SqliteConnection connection,
        DocumentKey key,
        string? before,
        bool conflict,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);

        var action = before is null
            ? Guid.TryParse(key.Id, out _) ? RestoreAction.Tombstone : RestoreAction.Unsupported
            : SqliteKnowledgeEventRepository.ReadsAsEvent(before) ? RestoreAction.Revert : RestoreAction.Unsupported;

        var held = await HeldRowAsync(connection, key.Id, cancellationToken).ConfigureAwait(false);
        var title = SqliteKnowledgeEventRepository.TitleOfImage(held)
            ?? SqliteKnowledgeEventRepository.TitleOfImage(before)
            ?? key.Id;
        return new RestoreStep(key, title, action, conflict);
    }

    public override async Task<bool> RestoreAsync(SqliteRestoreRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return Guid.TryParse(request.Key.Id, out var eventId)
            && await new SqliteKnowledgeEventRepository(request.RootDirectory, request.Time)
                .WriteBackAsync(eventId, request.Before, request.Held, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The row as a before-image would hold it — <c>id</c> and
    /// <c>document</c> — or null when there is none.</summary>
    private static async Task<string?> HeldRowAsync(SqliteConnection connection, string id, CancellationToken cancellationToken)
    {
        if (!await TableExistsAsync(connection, Table, cancellationToken).ConfigureAwait(false)) return null;

        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT json_object('id', id, 'document', document) FROM {Table} WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
    }
}
