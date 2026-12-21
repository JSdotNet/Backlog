using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Backlog.Infrastructure.Sqlite;

/// <summary>
/// The unit of work of one command over one <c>backlog.db</c>: one connection, opened by the first
/// store that opens the file while this is current, and one transaction, begun by the command's first
/// write. Every store that opens the same file through <see cref="SqliteSchema.OpenAsync"/> meanwhile
/// is handed that connection, and every write through <see cref="ChangeSetTransaction"/> joins that
/// transaction, naming its own change set in <c>journal_context</c>.
/// </summary>
/// <remarks>
/// Begun at the first write rather than at the first open, so the reads and any remote call before it
/// hold no write lock: SQLite has one writer per file.
/// Decision: local ADR 0086 §5 and §8
/// </remarks>
public sealed class SqliteUnitOfWork : UnitOfWork
{
    private SqliteUnitOfWorkConnection? _connection;
    private SqliteTransaction? _transaction;

    /// <summary>A unit of work over the database at <paramref name="databasePath"/>, current on the
    /// calling flow from now on.</summary>
    /// <param name="databasePath">The <c>backlog.db</c> it holds; a store opening any other file opens its own connection.</param>
    /// <param name="logger">Where an after-commit write that kept failing is reported.</param>
    public SqliteUnitOfWork(string databasePath, ILogger? logger = null)
        : base(logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        DatabasePath = Path.GetFullPath(databasePath);
    }

    /// <summary>The database file this unit of work holds, as a full path.</summary>
    public string DatabasePath { get; }

    /// <summary>The open SQLite unit of work on this flow, or null.</summary>
    public static new SqliteUnitOfWork? Current => UnitOfWork.Current as SqliteUnitOfWork;

    /// <summary>Whether a connection is open: some store has opened the file inside this unit of work.</summary>
    public bool HasConnection => _connection is not null;

    /// <summary>Whether the transaction has begun: some store has written inside this unit of work.</summary>
    public bool HasBegun => _transaction is not null;

    /// <summary>The unit of work open on this flow over <paramref name="databasePath"/>, or null.</summary>
    internal static SqliteUnitOfWork? Holding(string databasePath) =>
        Current is { } work && string.Equals(work.DatabasePath, Path.GetFullPath(databasePath), PathComparison) ? work : null;

    /// <summary>The one connection, opened on the first call and set up for <paramref name="schema"/>
    /// on each — one indexed read once the file is stamped.</summary>
    internal async Task<SqliteConnection> ConnectionAsync(SqliteSchemaDefinition schema, CancellationToken cancellationToken)
    {
        if (_connection is null)
        {
            var directory = Path.GetDirectoryName(DatabasePath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            var connection = new SqliteUnitOfWorkConnection(SqliteSchema.ConnectionString(DatabasePath), this);
            try
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                await SqliteSchema.EnsureAsync(connection, "PRAGMA journal_mode = WAL;", cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await connection.ReleaseAsync().ConfigureAwait(false);
                throw;
            }

            _connection = connection;
        }

        await SqliteSchema.EnsureSetUpAsync(_connection, schema, cancellationToken).ConfigureAwait(false);
        return _connection;
    }

    /// <summary>
    /// The transaction a write on the shared connection runs in, begun on the first write. With
    /// <paramref name="journal"/>, the write's change set — or its exemption — is named in
    /// <c>journal_context</c>, as <see cref="ChangeSetTransaction"/> names it on a connection of its own;
    /// without it, a write to a table no trigger journals leaves <c>journal_context</c> as it is.
    /// </summary>
    internal async Task<SqliteTransaction> JoinAsync(bool journal, CancellationToken cancellationToken)
    {
        var connection = _connection ?? throw new InvalidOperationException("No store has opened the database in this unit of work.");

        if (_transaction is null)
        {
            // The journal's setup first, so its DDL commits on its own and not with the command.
            await SqliteJournal.EnsureAsync(connection, cancellationToken).ConfigureAwait(false);

            // Immediate: the write lock is taken here, so a read the command decides on cannot be
            // overtaken by another writer, as each store's own immediate transaction promised.
            _transaction = connection.BeginTransaction(deferred: false);
        }

        if (!journal) return _transaction;

        var unjournalled = ChangeContext.IsUnjournalled;
        var changeSet = unjournalled ? null : ChangeContext.Current;

        if (changeSet is not null)
        {
            await SqliteChangeSets.RecordAsync(connection, _transaction, cancellationToken).ConfigureAwait(false);
        }

        if (unjournalled || changeSet is not null)
        {
            await SqliteJournal.EnterAsync(connection, _transaction, changeSet?.Id, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            // No change set and no exemption: the triggers file the write under an unknown writer,
            // as they do for a write made outside any transaction.
            await SqliteJournal.LeaveAsync(connection, _transaction, cancellationToken).ConfigureAwait(false);
        }

        return _transaction;
    }

    protected override async Task CommitCoreAsync(CancellationToken cancellationToken)
    {
        if (_connection is null) return;

        if (_transaction is not null)
        {
            await SqliteJournal.LeaveAsync(_connection, _transaction, cancellationToken).ConfigureAwait(false);
            await _transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            await _transaction.DisposeAsync().ConfigureAwait(false);
            _transaction = null;
        }

        await _connection.ReleaseAsync().ConfigureAwait(false);
        _connection = null;
    }

    protected override async ValueTask RollbackCoreAsync()
    {
        if (_transaction is not null)
        {
            await _transaction.DisposeAsync().ConfigureAwait(false);
            _transaction = null;
        }

        if (_connection is not null)
        {
            await _connection.ReleaseAsync().ConfigureAwait(false);
            _connection = null;
        }
    }

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}

/// <summary>Begins a <see cref="SqliteUnitOfWork"/> over the workspace's <c>backlog.db</c>, read per
/// command, as the backlog can move while the app is open.</summary>
/// <param name="databasePath">The database file a command begun now writes.</param>
/// <param name="logger">Where an after-commit write that kept failing is reported.</param>
public sealed class SqliteUnitOfWorkFactory(Func<string> databasePath, ILogger<SqliteUnitOfWork>? logger = null) : IUnitOfWorkFactory
{
    public UnitOfWork Begin() => new SqliteUnitOfWork(databasePath(), logger);
}

/// <summary>
/// The connection a <see cref="SqliteUnitOfWork"/> shares: a store's <c>await using</c> of it closes
/// nothing, so the stores of one command can each dispose what they opened, and only the unit of
/// work, once it commits or rolls back, closes it.
/// </summary>
internal sealed class SqliteUnitOfWorkConnection(string connectionString, SqliteUnitOfWork work) : SqliteConnection(connectionString)
{
    private bool _released;

    /// <summary>The unit of work this connection belongs to.</summary>
    public SqliteUnitOfWork Work { get; } = work;

    /// <summary>The unit of work's transaction once its first write began it, or null.</summary>
    internal SqliteTransaction? Pending => Transaction;

    /// <summary>A command that runs in the unit of work's transaction whatever the store set as its
    /// own: a store written for a connection of its own passes a null transaction to its reads.</summary>
    public override SqliteCommand CreateCommand() => new SqliteUnitOfWorkCommand(this) { CommandTimeout = DefaultTimeout };

    public override void Close()
    {
        if (_released) base.Close();
    }

    public override ValueTask DisposeAsync() => _released ? base.DisposeAsync() : ValueTask.CompletedTask;

    /// <summary>Closes the connection for good; the unit of work's call.</summary>
    public ValueTask ReleaseAsync()
    {
        _released = true;
        return base.DisposeAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (_released) base.Dispose(disposing);
    }
}

/// <summary>A command on the shared connection: a null transaction reads as the unit of work's.</summary>
internal sealed class SqliteUnitOfWorkCommand : SqliteCommand
{
    private readonly SqliteUnitOfWorkConnection _connection;

    public SqliteUnitOfWorkCommand(SqliteUnitOfWorkConnection connection)
    {
        _connection = connection;
        Connection = connection;
    }

    public override SqliteTransaction? Transaction
    {
        get => base.Transaction ?? _connection.Pending;
        set => base.Transaction = value;
    }
}
