using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Entities;
using Microsoft.Data.Sqlite;

namespace Backlog.Infrastructure.Sqlite;

/// <summary>
/// The outbox of <c>backlog.db</c>, which every module with a <see cref="DurableAttribute"/> handler
/// shares: one row per durable handler and event, written in the command's unit of work, so it
/// commits with the command or not at all, and read by the <see cref="OutboxDispatcher"/>. The
/// table is created by the first write or the dispatcher's first look, and so only in a host that
/// registers a durable handler.
/// </summary>
/// <remarks>
/// The shape of app-defaults' <c>IOutbox</c> (its ADR 0008) over hand-written SQL: only a handler's
/// oldest row can be claimed, a claim moves <c>attempts</c> so a host whose lease ran out no longer
/// finds the row, a handled row is deleted, and a row that failed its last attempt keeps its payload
/// and error with <c>due_at</c> empty.
/// Decision: local ADR 0086 §6
/// </remarks>
public sealed class OutboxWriter : IOutboxWriter
{
    /// <summary>How often a durable handler is tried before its row is given up.</summary>
    public const int MaxAttempts = 10;

    private readonly Func<string> _databasePath;
    private readonly OutboxWake _wake;
    private readonly TimeProvider _clock;

    /// <param name="databasePath">The <c>backlog.db</c> the rows go into, read per call.</param>
    /// <param name="wake">What the dispatcher waits on; signalled once a row's command commits.</param>
    /// <param name="clock">When a row is due; the system's when null.</param>
    public OutboxWriter(Func<string> databasePath, OutboxWake wake, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(databasePath);
        ArgumentNullException.ThrowIfNull(wake);

        _databasePath = databasePath;
        _wake = wake;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Writes the row in the unit of work's transaction when one holds the file, else on its
    /// own, and wakes the dispatcher once it commits.</summary>
    public async Task AddAsync(IDomainEvent domainEvent, Type handler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        ArgumentNullException.ThrowIfNull(handler);

        var path = _databasePath();
        await using var connection = await SqliteSchema.OpenAsync(path, Schema, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        if (SqliteUnitOfWork.Holding(path) is { } work)
        {
            // No journal: an outbox row is no document a person restores.
            command.Transaction = await work.JoinAsync(journal: false, cancellationToken).ConfigureAwait(false);
        }

        command.CommandText = "INSERT INTO outbox (handler, payload, due_at, attempts) VALUES ($handler, $payload, $due_at, 0);";
        command.Parameters.AddWithValue("$handler", Name(handler));
        command.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(domainEvent, domainEvent.GetType()));
        command.Parameters.AddWithValue("$due_at", _clock.GetUtcNow().ToUnixTimeMilliseconds());
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        UnitOfWork.AfterCommit(_wake.Signal);
    }

    /// <summary>The handler's oldest row when it is due, held for <paramref name="lease"/>; null when
    /// it has none, its oldest is not due, or another dispatcher claimed it first.</summary>
    internal async Task<OutboxMessage?> ClaimAsync(Type handler, TimeSpan lease, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);

        OutboxMessage head;
        await using (var read = connection.CreateCommand())
        {
            read.CommandText =
                """
                SELECT id, payload, due_at, attempts, last_error FROM outbox
                WHERE handler = $handler AND due_at IS NOT NULL
                ORDER BY id LIMIT 1;
                """;
            read.Parameters.AddWithValue("$handler", Name(handler));
            await using var reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;

            head = new OutboxMessage(
                reader.GetInt64(0),
                Name(handler),
                reader.GetString(1),
                reader.GetInt64(2),
                reader.GetInt32(3),
                reader.IsDBNull(4) ? null : reader.GetString(4));
        }

        var now = _clock.GetUtcNow();
        if (head.DueAt > now.ToUnixTimeMilliseconds()) return null;

        await using var claim = connection.CreateCommand();
        claim.CommandText = "UPDATE outbox SET attempts = $next, due_at = $due_at WHERE id = $id AND attempts = $attempts;";
        claim.Parameters.AddWithValue("$next", head.Attempts + 1);
        claim.Parameters.AddWithValue("$due_at", (now + lease).ToUnixTimeMilliseconds());
        claim.Parameters.AddWithValue("$id", head.Id);
        claim.Parameters.AddWithValue("$attempts", head.Attempts);

        return await claim.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1
            ? head with { Attempts = head.Attempts + 1 }
            : null;
    }

    /// <summary>Deletes the row its handler finished.</summary>
    internal async Task CompleteAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM outbox WHERE id = $id AND attempts = $attempts;";
        command.Parameters.AddWithValue("$id", message.Id);
        command.Parameters.AddWithValue("$attempts", message.Attempts);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Plans the next attempt, twice as far off as the last; false, with the row given up,
    /// when that was the last.</summary>
    internal async Task<bool> RetryAsync(OutboxMessage message, string error, CancellationToken cancellationToken)
    {
        var retry = message.Attempts < MaxAttempts;
        long? dueAt = retry
            ? (_clock.GetUtcNow() + TimeSpan.FromSeconds(Math.Pow(2, message.Attempts))).ToUnixTimeMilliseconds()
            : null;

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE outbox SET due_at = $due_at, last_error = $error WHERE id = $id AND attempts = $attempts;";
        command.Parameters.AddWithValue("$due_at", (object?)dueAt ?? DBNull.Value);
        command.Parameters.AddWithValue("$error", error);
        command.Parameters.AddWithValue("$id", message.Id);
        command.Parameters.AddWithValue("$attempts", message.Attempts);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        return retry;
    }

    /// <summary>When the earliest head row of <paramref name="handlers"/> falls due, or null when none
    /// has a row still to run.</summary>
    internal async Task<DateTimeOffset?> NextDueAsync(IEnumerable<Type> handlers, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);

        long? earliest = null;
        foreach (var handler in handlers)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT due_at FROM outbox WHERE handler = $handler AND due_at IS NOT NULL ORDER BY id LIMIT 1;";
            command.Parameters.AddWithValue("$handler", Name(handler));
            if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is long due && (earliest is null || due < earliest))
            {
                earliest = due;
            }
        }

        return earliest is { } at ? DateTimeOffset.FromUnixTimeMilliseconds(at) : null;
    }

    // Its own connection, never a unit of work's: the dispatcher runs after the commit.
    private Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken) =>
        SqliteSchema.OpenOwnAsync(_databasePath(), Schema, cancellationToken);

    /// <summary>The name a row keys its handler by: the class's full name, so a change that renames
    /// or moves a durable handler renames its rows with it.</summary>
    internal static string Name(Type handler) => handler.FullName ?? handler.Name;

    /// <summary>The outbox table, set up on the first open of a host that writes or dispatches a row.</summary>
    internal static readonly SqliteSchemaDefinition Schema = new(
        owner: "outbox",
        ddl: """
            CREATE TABLE IF NOT EXISTS outbox (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                handler    TEXT NOT NULL,
                payload    TEXT NOT NULL,
                due_at     INTEGER NULL,
                attempts   INTEGER NOT NULL DEFAULT 0,
                last_error TEXT NULL
            );
            CREATE INDEX IF NOT EXISTS outbox_handler ON outbox (handler, id);
            """);
}

/// <summary>One durable handler's run of one event, as the outbox keeps it.</summary>
/// <param name="Id">The row's id; the handler's rows run in its order.</param>
/// <param name="Handler">The durable handler's full type name.</param>
/// <param name="Payload">The event as JSON.</param>
/// <param name="DueAt">When the next attempt is due, in Unix milliseconds; null once given up.</param>
/// <param name="Attempts">The attempts made so far.</param>
/// <param name="LastError">The error code of the last failed attempt.</param>
internal sealed record OutboxMessage(long Id, string Handler, string Payload, long? DueAt, int Attempts, string? LastError)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"outbox {Id} for {Handler}");
}

/// <summary>Wakes the <see cref="OutboxDispatcher"/> when a command that wrote an outbox row commits,
/// so a durable handler runs at once rather than at its next timer.</summary>
public sealed class OutboxWake
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    /// <summary>Wakes the dispatcher; a wake already pending absorbs this one.</summary>
    public void Signal() => _channel.Writer.TryWrite(true);

    /// <summary>Completes on the next wake, or at once when one is pending.</summary>
    internal Task WaitAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAsync(cancellationToken).AsTask();
}
