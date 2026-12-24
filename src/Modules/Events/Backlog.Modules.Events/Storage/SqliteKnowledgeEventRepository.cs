using System.Globalization;
using System.Text.Json;

using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Events;
using Backlog.Modules.Events.Contracts;
using Backlog.Modules.Events.Contracts.DataTransferObjects;
using Backlog.Modules.Events.Domain;
using Backlog.SharedKernel.Handlers;

using Microsoft.Data.Sqlite;

using Backlog.Infrastructure.Sqlite;

namespace Backlog.Modules.Events.Storage;

/// <summary>
/// Local-first <see cref="IKnowledgeEventRepository"/>: one row per knowledge event in
/// <c>events_knowledge_events</c>, in the same SQLite database the tasks live in (local ADR 0086 §1,
/// ADR 0101 §2), each row the whole event as one JSON document beside its state.
/// Creates only its own table, under its own schema stamp (local ADR 0086 §4); a document that will not
/// parse is skipped, never rewritten. Also answers <see cref="IKnowledgeEventReplicaStore"/>, comparing
/// stamps as their stored <c>"O"</c> UTC strings. A removed event keeps its row, left out by
/// <see cref="GetAsync"/> and <see cref="ListAsync"/> but carried by replication. Answers
/// <see cref="IKnowledgeEventReads"/> too, from the rows' state and documents, with no event loaded.
/// </summary>
public sealed class SqliteKnowledgeEventRepository : IKnowledgeEventRepository, IKnowledgeEventReplicaStore, IKnowledgeEventReads
{
    private readonly string _databasePath;
    private readonly TimeProvider _clock;

    /// <summary>A repository over the database in the given folder, or in the default per-user
    /// app-data folder when null — the same file the tasks use.</summary>
    public SqliteKnowledgeEventRepository(string? rootDir = null, TimeProvider? clock = null)
    {
        var root = rootDir ?? SqliteDatabaseFile.DefaultRoot;

        _databasePath = SqliteDatabaseFile.PathFor(root);
        _clock = clock ?? TimeProvider.System;
    }

    public string DatabasePath => _databasePath;

    public async Task<KnowledgeEvent?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT document FROM events_knowledge_events WHERE id = $id;";
        command.Parameters.AddWithValue("$id", Key(id));

        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string document
            && Parse(document) is { IsRemoved: false } knowledgeEvent
            ? knowledgeEvent
            : null;
    }

    public async Task<bool> IsRemovedAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT document FROM events_knowledge_events WHERE id = $id;";
        command.Parameters.AddWithValue("$id", Key(id));

        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string document
            && Parse(document) is { IsRemoved: true };
    }

    public async Task<IReadOnlyList<KnowledgeEvent>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText = "SELECT document FROM events_knowledge_events ORDER BY created_at, id;";

        var all = new List<KnowledgeEvent>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (Parse(reader.GetString(0)) is { IsRemoved: false } knowledgeEvent) all.Add(knowledgeEvent);
        }

        return all;
    }

    public async Task<IReadOnlyList<DecidedEventDto>> ListDecidedAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        // The state column is the document's state, written beside it on every save.
        command.CommandText =
            """
            SELECT document FROM events_knowledge_events
            WHERE state IN ('Considering', 'Going', 'Attended', 'Harvested')
            ORDER BY created_at, id;
            """;

        var decided = new List<DecidedEventDto>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (DecidedOf(reader.GetString(0)) is { } read) decided.Add(read);
        }

        return decided;
    }

    /// <summary>A decided event as the read contract answers it, straight from its document; null for a
    /// removed one, one not decided, or a document that does not read as an event, which
    /// <see cref="ListAsync"/> skips too: the same check decides both.</summary>
    private static DecidedEventDto? DecidedOf(string document)
    {
        if (string.IsNullOrWhiteSpace(document)) return null;

        KnowledgeEventDocument? read;
        try
        {
            read = JsonSerializer.Deserialize<KnowledgeEventDocument>(document, KnowledgeEventDocument.JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }

        if (read is not { Removed: false } || !read.ReadsAsEvent()) return null;
        if (read.State is not (KnowledgeEventState.Considering or KnowledgeEventState.Going or KnowledgeEventState.Attended or KnowledgeEventState.Harvested))
            return null;

        return new DecidedEventDto(
            read.Id,
            read.Title.Trim(),
            read.State,
            read.Start?.Date,
            read.End?.Date,
            Blank(read.Place?.Venue),
            read.Place?.Online ?? false,
            [.. (read.KeyDates ?? []).OfType<KeyDateDocument>().Select(keyDate => new KeyDateDto(keyDate.Date, keyDate.Label?.Trim() ?? string.Empty))],
            read.Place?.Address is { } address ? OneLine(address) : null);
    }

    /// <summary>An address on one line: street, then postcode and town, then country, each part
    /// that is there.</summary>
    private static string OneLine(AddressDocument address) =>
        string.Join(", ", new[] { Blank(address.Street), Joined(Blank(address.Postcode), Blank(address.Town)), Blank(address.Country) }.OfType<string>());

    private static string? Joined(string? postcode, string? town) =>
        postcode is null ? town : town is null ? postcode : $"{postcode} {town}";

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public async Task<IReadOnlyList<ListedKnowledgeEvent>> ListListedAsync(CancellationToken cancellationToken = default) =>
        [.. (await ListAsync(cancellationToken).ConfigureAwait(false)).Select(Services.KnowledgeEventViews.Listed)];

    public async Task SaveAsync(KnowledgeEvent knowledgeEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(knowledgeEvent);

        var document = JsonSerializer.Serialize(KnowledgeEventDocument.From(knowledgeEvent), KnowledgeEventDocument.JsonOptions);

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        var now = Stamp(await NextStampAsync(connection, knowledgeEvent.Id, cancellationToken).ConfigureAwait(false));

        // Under the current change set (local ADR 0086 §7), so the revision the trigger
        // writes is filed under it: an add_knowledge_event call, an edit in the Events pane.
        await using var journal = await ChangeSetTransaction.BeginAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = journal.Transaction;

        // created_at is left out of the update, so the first save's stamp is the one kept.
        command.CommandText =
            """
            INSERT INTO events_knowledge_events (id, state, created_at, updated_at, document)
            VALUES ($id, $state, $now, $now, $document)
            ON CONFLICT(id) DO UPDATE SET
                state = excluded.state,
                updated_at = excluded.updated_at,
                document = excluded.document;
            """;

        command.Parameters.AddWithValue("$id", Key(knowledgeEvent.Id));
        command.Parameters.AddWithValue("$state", knowledgeEvent.State.ToString());
        command.Parameters.AddWithValue("$now", now);
        command.Parameters.AddWithValue("$document", document);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        await journal.CommitAsync(cancellationToken).ConfigureAwait(false);
        UnitOfWork.Track(knowledgeEvent, KnowledgeEventKind, Key(knowledgeEvent.Id));
    }

    /// <summary>
    /// Takes the event back to the before-image a change set left (local ADR 0086 §9), while
    /// its row still holds the stamp <paramref name="held"/>; true when it wrote. With
    /// <paramref name="beforeJson"/> null the change set added the event, so it is removed
    /// through <see cref="KnowledgeEvent.Remove"/> — a tombstone the other devices hear —
    /// unless a harvest task holds it. Otherwise the prior document and state come back,
    /// stamped past the version held.
    /// </summary>
    internal async Task<bool> WriteBackAsync(Guid id, string? beforeJson, string? held, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        string document;
        string state;

        if (beforeJson is null)
        {
            await using var read = connection.CreateCommand();
            read.CommandText = "SELECT document FROM events_knowledge_events WHERE id = $id;";
            read.Parameters.AddWithValue("$id", Key(id));

            if (await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not string stored
                || Parse(stored) is not { IsRemoved: false } current
                || current.Remove() is Failure)
            {
                return false;
            }

            document = JsonSerializer.Serialize(KnowledgeEventDocument.From(current), KnowledgeEventDocument.JsonOptions);
            state = current.State.ToString();
        }
        else
        {
            if (Field(beforeJson, "document") is not { } prior || Parse(prior) is not { } previous) return false;

            document = prior;
            state = Field(beforeJson, "state") ?? previous.State.ToString();
        }

        var stamp = Stamp(await NextStampAsync(connection, id, cancellationToken).ConfigureAwait(false));

        await using var journal = await ChangeSetTransaction.BeginAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = journal.Transaction;
        command.CommandText = held is null
            ? """
              INSERT OR IGNORE INTO events_knowledge_events (id, state, created_at, updated_at, document)
              VALUES ($id, $state, $created_at, $stamp, $document);
              """
            : """
              UPDATE events_knowledge_events SET state = $state, updated_at = $stamp, document = $document
              WHERE id = $id AND updated_at = $held;
              """;
        command.Parameters.AddWithValue("$id", Key(id));
        command.Parameters.AddWithValue("$state", state);
        command.Parameters.AddWithValue("$stamp", stamp);
        command.Parameters.AddWithValue("$document", document);
        command.Parameters.AddWithValue("$created_at", (beforeJson is null ? null : Field(beforeJson, "created_at")) ?? stamp);
        if (held is not null) command.Parameters.AddWithValue("$held", held);

        if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 0) return false;

        await journal.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>The title a before-image's document holds, or null.</summary>
    internal static string? TitleOfImage(string? beforeJson) =>
        beforeJson is not null && Field(beforeJson, "document") is { } document && Parse(document) is { } knowledgeEvent
            ? knowledgeEvent.Title
            : null;

    /// <summary>Whether a before-image holds an event this build can write back.</summary>
    internal static bool ReadsAsEvent(string beforeJson) =>
        Field(beforeJson, "document") is { } document && Parse(document) is not null;

    private static string? Field(string image, string name)
    {
        try
        {
            using var parsed = JsonDocument.Parse(image);
            return parsed.RootElement.ValueKind is JsonValueKind.Object
                && parsed.RootElement.TryGetProperty(name, out var value)
                && value.ValueKind is JsonValueKind.String
                    ? value.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<StoredKnowledgeEvent>> ListChangedSinceAsync(
        DateTimeOffset since,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();

        command.CommandText =
            "SELECT document, updated_at FROM events_knowledge_events WHERE updated_at > $since ORDER BY updated_at, id;";
        command.Parameters.AddWithValue("$since", Stamp(since));

        var changed = new List<StoredKnowledgeEvent>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (Parse(reader.GetString(0)) is { } knowledgeEvent)
            {
                changed.Add(new StoredKnowledgeEvent(knowledgeEvent, ReadStamp(reader.GetString(1))));
            }
        }

        return changed;
    }

    public async Task<bool> SaveReplicatedAsync(
        KnowledgeEvent knowledgeEvent,
        DateTimeOffset updatedAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(knowledgeEvent);

        var document = JsonSerializer.Serialize(KnowledgeEventDocument.From(knowledgeEvent), KnowledgeEventDocument.JsonOptions);

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var journal = await ChangeSetTransaction.BeginAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = journal.Transaction;

        // The WHERE on the update is the latest-write-wins rule, decided by SQLite in the same
        // statement as the write: a row saved here after the copy was read is never overwritten
        // by it. An update the WHERE stops counts no change.
        command.CommandText =
            """
            INSERT INTO events_knowledge_events (id, state, created_at, updated_at, document)
            VALUES ($id, $state, $now, $stamp, $document)
            ON CONFLICT(id) DO UPDATE SET
                state = excluded.state,
                updated_at = excluded.updated_at,
                document = excluded.document
            WHERE excluded.updated_at > events_knowledge_events.updated_at;
            """;

        command.Parameters.AddWithValue("$id", Key(knowledgeEvent.Id));
        command.Parameters.AddWithValue("$state", knowledgeEvent.State.ToString());
        command.Parameters.AddWithValue("$now", Stamp(_clock.GetUtcNow()));
        command.Parameters.AddWithValue("$stamp", Stamp(updatedAt));
        command.Parameters.AddWithValue("$document", document);

        var written = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
        await journal.CommitAsync(cancellationToken).ConfigureAwait(false);
        return written;
    }

    /// <summary>
    /// Now, but never at or before the stamp the row already holds. A copy pulled from a desktop
    /// whose clock runs ahead keeps that desktop's stamp; an edit saved over it at this clock's
    /// earlier now would sit below the push watermark and be refused by every replica as no
    /// later, so it is lost to the other devices. One tick past the held stamp keeps it the
    /// latest write — the rule <c>SqliteGoalRepository</c> and the devbook subject store follow.
    /// </summary>
    private async Task<DateTimeOffset> NextStampAsync(SqliteConnection connection, Guid id, CancellationToken cancellationToken)
    {
        var stamp = _clock.GetUtcNow();

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT updated_at FROM events_knowledge_events WHERE id = $id;";
        command.Parameters.AddWithValue("$id", Key(id));

        if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string stored)
        {
            var held = ReadStamp(stored);
            if (stamp <= held) stamp = held.AddTicks(1);
        }

        return stamp;
    }

    private static DateTimeOffset ReadStamp(string stamp) =>
        DateTimeOffset.Parse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    /// <summary>The stored event, or null for a document this build cannot read.</summary>
    private static KnowledgeEvent? Parse(string document)
    {
        if (string.IsNullOrWhiteSpace(document)) return null;

        try
        {
            return JsonSerializer.Deserialize<KnowledgeEventDocument>(document, KnowledgeEventDocument.JsonOptions)?.ToKnowledgeEvent();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Key(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    private static string Stamp(DateTimeOffset stamp) => stamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static Task<SqliteConnection> OpenAsync(string databasePath, CancellationToken cancellationToken) =>
        SqliteJournal.OpenJournalledAsync(databasePath, Schema, JournalSchema, cancellationToken);

    /// <summary>What <c>revisions.document_kind</c> calls a knowledge event.</summary>
    internal const string KnowledgeEventKind = "knowledge-event";

    /// <summary>The triggers that write a <c>knowledge-event</c> revision for every insert
    /// into and update of <c>events_knowledge_events</c> (local ADR 0086 §7), a removal's
    /// tombstone included.</summary>
    internal static readonly SqliteSchemaDefinition JournalSchema = new(
        owner: "journal:events_knowledge_events",
        ddl: SqliteJournal.Triggers("events_knowledge_events", KnowledgeEventKind, ["id", "state", "created_at", "updated_at", "document"]));

    /// <summary>
    /// The table's migration: idempotent DDL run on any open the file is not yet stamped for
    /// (local ADR 0086 §1 and §4), under its own stamp. An existing <c>backlog.db</c> gains the
    /// table and loses nothing.
    /// </summary>
    internal static readonly SqliteSchemaDefinition Schema = new(
        owner: "events_knowledge_events",
        ddl: """
            CREATE TABLE IF NOT EXISTS events_knowledge_events (
                id         TEXT PRIMARY KEY NOT NULL,
                state      TEXT NOT NULL,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                document   TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_events_knowledge_events_state ON events_knowledge_events (state);
            """);
}
