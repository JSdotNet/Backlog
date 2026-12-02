using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.SharedKernel.Changes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Inbox.Adapters.Sqlite;

/// <summary>The Inbox's store in <c>backlog.db</c>: its items, lists and groups.</summary>
public static class InboxSqliteRegistration
{
    /// <summary>Where the Inbox's tables are set up among the others: after Goals'.</summary>
    public const int BootstrapOrder = 300;

    /// <summary>Registers the inbox store, one singleton rooted at
    /// <paramref name="rootDirectory"/> behind both of the module's repository ports, its
    /// tables' bootstrap, and the journalled kind the change journal restores an item
    /// through.</summary>
    public static IServiceCollection AddInboxSqlite(this IServiceCollection services, Func<IServiceProvider, string> rootDirectory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(rootDirectory);

        services.AddSqliteBootstrap(new SqliteBootstrap(
            "inbox",
            BootstrapOrder,
            [SqliteInboxRepository.Schema, SqliteInboxRepository.JournalSchema]));

        services.AddSingleton(sp => new RootedSqliteInboxRepository(() => rootDirectory(sp)));
        services.AddSingleton<IInboxItemRepository>(sp => sp.GetRequiredService<RootedSqliteInboxRepository>());
        services.AddSingleton<IInboxOrganizerRepository>(sp => sp.GetRequiredService<RootedSqliteInboxRepository>());

        services.AddSingleton<SqliteJournalledKind>(new InboxItemJournalledKind());

        return services;
    }
}

/// <summary>
/// An inbox item as the change journal restores it (local ADR 0071 §4): an item a triage
/// routed or archived is reopened through the item's own way back, which withdraws the
/// replica's acknowledgement. An item the change set captured has no tombstone of its own
/// and stays.
/// </summary>
public sealed class InboxItemJournalledKind : SqliteJournalledKind
{
    public override IReadOnlyCollection<string> Kinds { get; } = [SqliteInboxRepository.InboxItemKind];

    public override Task<string?> HeldStampAsync(SqliteConnection connection, string id, CancellationToken cancellationToken) =>
        UpdatedAtAsync(connection, "inbox_items", id, cancellationToken);

    public override async Task<RestoreStep> PlanAsync(
        SqliteConnection connection,
        DocumentKey key,
        string? before,
        bool conflict,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);

        var prior = before is null
            ? null
            : await SqliteInboxRepository.ReadBeforeImageAsync(connection, before, cancellationToken).ConfigureAwait(false);

        // Captured by the change set: the inbox has no tombstone, so the item stays.
        var action = prior is not null ? RestoreAction.Revert : RestoreAction.Unsupported;
        return new RestoreStep(key, prior?.Title ?? key.Id, action, conflict);
    }

    public override async Task<bool> RestoreAsync(SqliteRestoreRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return request.Before is not null
            && await new SqliteInboxRepository(request.RootDirectory)
                .WriteBackAsync(request.Before, request.Held, request.Time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
    }
}
