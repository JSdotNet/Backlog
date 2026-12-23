using Backlog.SharedKernel.Changes;
using Microsoft.Data.Sqlite;

namespace Backlog.Infrastructure.Sqlite.Changes;

/// <summary>
/// The transaction a write of a journalled table runs in (local ADR 0086 §7). While
/// a change set is current it records the change set and names it in
/// <c>journal_context</c>, so the table's triggers file their revisions under it;
/// inside <see cref="ChangeContext.Unjournalled"/> it marks the write as kept out of
/// the journal instead. <see cref="CommitAsync"/> empties <c>journal_context</c>
/// before it commits. With neither, and no transaction asked for, <see cref="Transaction"/>
/// is null and the triggers record the write under an unknown writer.
/// <para>
/// On the connection a <see cref="SqliteUnitOfWork"/> shares, it is that unit of work's one
/// transaction instead: the write joins it, and <see cref="CommitAsync"/> and disposing leave
/// the commit to the unit of work (local ADR 0086 §8).
/// </para>
/// </summary>
public sealed class ChangeSetTransaction : IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly bool _journalled;
    private readonly bool _owned;

    private ChangeSetTransaction(SqliteConnection connection, SqliteTransaction? transaction, bool journalled, bool owned = true)
    {
        _connection = connection;
        Transaction = transaction;
        _journalled = journalled;
        _owned = owned;
    }

    /// <summary>The transaction for the write's commands, or null when none is
    /// needed.</summary>
    public SqliteTransaction? Transaction { get; }

    /// <summary>Opens the transaction and names the current change set in it, or does
    /// nothing when there is none and <paramref name="requireTransaction"/> is false.
    /// Call it before any other statement of the write's own that should commit with
    /// it.</summary>
    public static Task<ChangeSetTransaction> BeginAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken) =>
        BeginAsync(connection, requireTransaction: false, cancellationToken);

    /// <inheritdoc cref="BeginAsync(SqliteConnection, CancellationToken)"/>
    public static async Task<ChangeSetTransaction> BeginAsync(
        SqliteConnection connection,
        bool requireTransaction,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        if (connection is SqliteUnitOfWorkConnection shared)
        {
            return new ChangeSetTransaction(
                connection, await shared.Work.JoinAsync(journal: true, cancellationToken).ConfigureAwait(false), false, owned: false);
        }

        var unjournalled = ChangeContext.IsUnjournalled;
        var changeSet = unjournalled ? null : ChangeContext.Current;
        var journalled = unjournalled || changeSet is not null;

        if (!journalled && !requireTransaction) return new ChangeSetTransaction(connection, null, false);

        if (journalled) await SqliteJournal.EnsureAsync(connection, cancellationToken).ConfigureAwait(false);

        var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (changeSet is not null)
            {
                await SqliteChangeSets.RecordAsync(connection, transaction, cancellationToken).ConfigureAwait(false);
            }

            if (journalled)
            {
                await SqliteJournal.EnterAsync(connection, transaction, changeSet?.Id, cancellationToken).ConfigureAwait(false);
            }
        }
        catch
        {
            await transaction.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        return new ChangeSetTransaction(connection, transaction, journalled);
    }

    /// <summary>A transaction for a write to tables no trigger journals: its own on a connection of
    /// its own, the unit of work's on the shared one, where <c>journal_context</c> is left as it is.
    /// What a store that began a transaction itself calls instead.</summary>
    public static async Task<ChangeSetTransaction> BeginUnjournalledAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        if (connection is SqliteUnitOfWorkConnection shared)
        {
            return new ChangeSetTransaction(
                connection, await shared.Work.JoinAsync(journal: false, cancellationToken).ConfigureAwait(false), false, owned: false);
        }

        // Immediate, as each store that began its own asked: the read before the write holds the lock.
        cancellationToken.ThrowIfCancellationRequested();
        return new ChangeSetTransaction(connection, connection.BeginTransaction(deferred: false), false);
    }

    /// <summary>Commits the write; on the shared connection, nothing until the unit of work commits.</summary>
    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        if (Transaction is null || !_owned) return;

        if (_journalled)
        {
            await SqliteJournal.LeaveAsync(_connection, Transaction, cancellationToken).ConfigureAwait(false);
        }

        await Transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Rolls back a write that did not commit; on the shared connection, nothing — the unit of
    /// work decides.</summary>
    public ValueTask DisposeAsync() => _owned ? Transaction?.DisposeAsync() ?? ValueTask.CompletedTask : ValueTask.CompletedTask;
}
