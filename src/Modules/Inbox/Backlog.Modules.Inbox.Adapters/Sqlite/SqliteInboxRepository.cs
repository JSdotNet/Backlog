using System.Data;
using System.Globalization;
using System.Text.Json;

using Backlog.Modules.Inbox;
using Backlog.Modules.Inbox.Abstractions;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Inbox.DomainModels;

using Microsoft.Data.Sqlite;

using Backlog.Infrastructure.Sqlite;

namespace Backlog.Modules.Inbox.Adapters.Sqlite;

/// <summary>
/// Local-first store for the Inbox module — its items and their files, lists and
/// groups — in four tables of the same <c>backlog.db</c> the tasks and the
/// roadmap plan live in. Fully offline; no cloud dependency.
/// <para>
/// One class answering both <see cref="IInboxItemRepository"/> and
/// <see cref="IInboxOrganizerRepository"/>, because the two ports are one
/// module's persistence over one file and splitting them would be two copies
/// of the same <c>OpenAsync</c>. The ports stay separate on the module side,
/// where the separation means something.
/// </para>
/// <para>
/// This repository creates <em>only</em> its own tables, and never reads
/// <c>tasks</c> or <c>work_plan</c>. Inherited ADR 0014 puts persistence in
/// the hands of the module that owns the data; what the adapters here share is
/// a file, not a schema. The tables are created by idempotent
/// <c>IF NOT EXISTS</c> DDL on any open the file is not yet stamped for (local
/// ADR 0003); a column added later goes in <see cref="Schema"/>'s added
/// columns (local ADR 0006) — the
/// first was <c>dismissed_suggestions</c>, the suggestions a reader turned down,
/// the second <c>duplicate_of</c>, the item one was archived as a duplicate of,
/// and the third <c>duplicate_of_task</c>, whether that id is a backlog task's.
/// </para>
/// <para>
/// Lists and groups are hard-deleted. Tombstoning is for documents that travel
/// (local ADR 0005) and nothing replicates the organiser. So are items: a
/// deleted item's row and files go, and all that stays — in
/// <c>inbox_deleted_captures</c>, and only for an item from the replica — is
/// the acknowledgement the phone is still owed; for any other item, its id in
/// <c>inbox_dismissed_captures</c>, so a feed cannot bring it back.
/// </para>
/// </summary>
public sealed class SqliteInboxRepository : IInboxItemRepository, IInboxOrganizerRepository
{
    // The SELECT lists, and with them the column ordinals every read below uses.
    private const string ItemColumns =
        "id, title, body_md, source_url, captured_at, received_at, status, deferred_until, kind, " +
        "channel, person, tags, repo_ids, list_id, routing_domain, routing_repo_ids, routing_task_ids, " +
        "routed_at, replica_backed, replica_ack_pending, updated_at, dismissed_suggestions, duplicate_of, duplicate_of_task, " +
        "edited_at, note_push_pending, restored_at, event_facts, routing_event_id";

    private const string AttachmentColumns =
        "item_id, attachment_id, name, content_type, size_bytes, sha256, local_path, downloaded_at, last_error, sort_order";

    private const string ListColumns = "id, name, group_id, sort_order, created_at, updated_at";

    private const string GroupColumns = "id, name, sort_order, created_at, updated_at";

    private readonly string _databasePath;

    /// <summary>Creates a repository over the database in the given folder, or
    /// in the default per-user app-data folder when null. The same root the
    /// tasks use, and the same file inside it.</summary>
    public SqliteInboxRepository(string? rootDir = null)
    {
        var root = rootDir ?? SqliteDatabaseFile.DefaultRoot;

        _databasePath = SqliteDatabaseFile.PathFor(root);
    }

    /// <summary>The database file this repository reads and writes — the same
    /// one <see cref="SqliteTaskRepository"/> uses.</summary>
    public string DatabasePath => _databasePath;

    // --- Items --------------------------------------------------------------

    public Task SaveAsync(InboxItem item, CancellationToken cancellationToken = default) =>
        SaveCoreAsync(item, held: null, conditional: false, forgetDeletion: false, cancellationToken);

    /// <summary>
    /// Saves <paramref name="item"/> as <see cref="SaveAsync"/> does, but only while its
    /// row still holds the stamp <paramref name="held"/> — or, with
    /// <paramref name="held"/> null, while there is no row — so a restore never writes
    /// over an edit made since (local ADR 0071 §4). True when it wrote.
    /// <para>
    /// A row written where none was held brings back an item a delete removed, so the
    /// same transaction drops what that delete left behind for the id: its deleted-capture
    /// row, whose tombstone would otherwise go to the phone on every drain for an item that
    /// exists again, and its dismissed-capture row. The item's own flags carry what the
    /// phone is owed now.
    /// </para>
    /// </summary>
    internal Task<bool> SaveIfHeldAsync(InboxItem item, string? held, CancellationToken cancellationToken = default) =>
        SaveCoreAsync(item, held, conditional: true, forgetDeletion: held is null, cancellationToken);

    private async Task<bool> SaveCoreAsync(InboxItem item, string? held, bool conditional, bool forgetDeletion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        // One transaction for the row and its files, so a reader never sees an
        // item with half its attachments — the rows are replaced whole below. The
        // transaction names the current change set (local ADR 0071 §2), so the
        // revision the trigger writes is filed under it.
        await using var journal = await ChangeSetTransaction
            .BeginAsync(connection, requireTransaction: true, cancellationToken)
            .ConfigureAwait(false);
        var transaction = journal.Transaction!;
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;

        // A conditional save updates only the row it was read at; one with no row to
        // hold inserts, and the insert's conflict then counts no change.
        var guard = !conditional ? string.Empty
            : held is null ? "WHERE 0"
            : "WHERE inbox_items.updated_at = $held";
        if (conditional && held is not null) command.Parameters.AddWithValue("$held", held);

        // One statement for create and update alike: the aggregate is written
        // whole either way, so there is nothing for two code paths to disagree
        // about.
        command.CommandText = $"""
            INSERT INTO inbox_items ({ItemColumns})
            VALUES (
                $id, $title, $body_md, $source_url, $captured_at, $received_at, $status, $deferred_until, $kind,
                $channel, $person, $tags, $repo_ids, $list_id, $routing_domain, $routing_repo_ids, $routing_task_ids,
                $routed_at, $replica_backed, $replica_ack_pending, $updated_at, $dismissed_suggestions, $duplicate_of,
                $duplicate_of_task, $edited_at, $note_push_pending, $restored_at, $event_facts, $routing_event_id)
            ON CONFLICT(id) DO UPDATE SET
                title = excluded.title,
                body_md = excluded.body_md,
                source_url = excluded.source_url,
                captured_at = excluded.captured_at,
                received_at = excluded.received_at,
                status = excluded.status,
                deferred_until = excluded.deferred_until,
                kind = excluded.kind,
                channel = excluded.channel,
                person = excluded.person,
                tags = excluded.tags,
                repo_ids = excluded.repo_ids,
                list_id = excluded.list_id,
                routing_domain = excluded.routing_domain,
                routing_repo_ids = excluded.routing_repo_ids,
                routing_task_ids = excluded.routing_task_ids,
                routed_at = excluded.routed_at,
                replica_backed = excluded.replica_backed,
                replica_ack_pending = excluded.replica_ack_pending,
                updated_at = excluded.updated_at,
                dismissed_suggestions = excluded.dismissed_suggestions,
                duplicate_of = excluded.duplicate_of,
                duplicate_of_task = excluded.duplicate_of_task,
                edited_at = excluded.edited_at,
                note_push_pending = excluded.note_push_pending,
                restored_at = excluded.restored_at,
                event_facts = excluded.event_facts,
                routing_event_id = excluded.routing_event_id
            {guard};
            """;

        command.Parameters.AddWithValue("$id", item.Id.ToString());
        command.Parameters.AddWithValue("$title", item.Title);
        command.Parameters.AddWithValue("$body_md", item.BodyMd);
        command.Parameters.AddWithValue("$source_url", Nullable(item.SourceUrl));
        command.Parameters.AddWithValue("$captured_at", WriteInstant(item.CapturedAt));
        command.Parameters.AddWithValue("$received_at", WriteInstant(item.ReceivedAt));
        command.Parameters.AddWithValue("$status", InboxEnumMap.ToWire(item.Status));
        command.Parameters.AddWithValue("$deferred_until", Nullable(WriteDate(item.DeferredUntil)));
        // The raw slug rather than ToWire(Kind), so a kind this build could not
        // read goes back exactly as it came.
        command.Parameters.AddWithValue("$kind", item.KindSlug);
        command.Parameters.AddWithValue("$channel", item.Source.Channel);
        command.Parameters.AddWithValue("$person", Nullable(item.Source.Person));
        command.Parameters.AddWithValue("$tags", SqliteJsonColumns.Write(
            item.Tags.Select(tag => new InboxTagPayload(tag.Name, tag.AutoGenerated)).ToList()));
        command.Parameters.AddWithValue("$repo_ids", SqliteJsonColumns.Write(item.RepoIds));
        command.Parameters.AddWithValue("$list_id", Nullable(item.ListId?.ToString()));
        command.Parameters.AddWithValue("$routing_domain", Nullable(item.Routing is { } routing ? InboxEnumMap.ToWire(routing.Domain) : null));
        command.Parameters.AddWithValue("$routing_repo_ids", SqliteJsonColumns.Write(item.Routing?.RepoIds ?? []));
        command.Parameters.AddWithValue("$routing_task_ids", SqliteJsonColumns.Write(
            (item.Routing?.TaskIds ?? []).Select(id => id.ToString()).ToList()));
        command.Parameters.AddWithValue("$routed_at", Nullable(item.Routing is { } routed ? WriteInstant(routed.RoutedAt) : null));
        command.Parameters.AddWithValue("$replica_backed", item.ReplicaBacked ? 1 : 0);
        command.Parameters.AddWithValue("$replica_ack_pending", item.ReplicaAckPending ? 1 : 0);
        command.Parameters.AddWithValue("$updated_at", WriteInstant(item.UpdatedAt));
        command.Parameters.AddWithValue("$dismissed_suggestions", SqliteJsonColumns.Write(item.DismissedSuggestions));
        command.Parameters.AddWithValue("$duplicate_of", Nullable(item.DuplicateOf?.ToString()));
        command.Parameters.AddWithValue("$duplicate_of_task", item.DuplicateOfTask ? 1 : 0);
        command.Parameters.AddWithValue("$edited_at", WriteInstant(item.EditedAt));
        command.Parameters.AddWithValue("$note_push_pending", item.NotePushPending ? 1 : 0);
        command.Parameters.AddWithValue("$restored_at", Nullable(item.RestoredAt is { } restored ? WriteInstant(restored) : null));
        command.Parameters.AddWithValue("$event_facts", Nullable(WriteEventFacts(item.EventFacts)));
        command.Parameters.AddWithValue("$routing_event_id", Nullable(item.Routing?.EventId?.ToString()));

        var written = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        if (conditional && written == 0) return false;

        await SaveAttachmentsAsync(connection, transaction, item, cancellationToken).ConfigureAwait(false);

        if (forgetDeletion)
        {
            await using var forget = connection.CreateCommand();
            forget.Transaction = transaction;
            forget.CommandText = """
                DELETE FROM inbox_deleted_captures WHERE id = $id;
                DELETE FROM inbox_dismissed_captures WHERE id = $id;
                """;
            forget.Parameters.AddWithValue("$id", item.Id.ToString());
            await forget.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await journal.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>Replaces the item's attachment rows with the aggregate's list —
    /// the same whole-aggregate write the item row gets, over a child table
    /// because a list of files is not a JSON column anything should have to
    /// parse to answer "which items still wait for a file".</summary>
    private static async Task SaveAttachmentsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        InboxItem item,
        CancellationToken cancellationToken)
    {
        await using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM inbox_item_attachments WHERE item_id = $item_id;";
            delete.Parameters.AddWithValue("$item_id", item.Id.ToString());
            await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        for (var order = 0; order < item.Attachments.Count; order++)
        {
            var attachment = item.Attachments[order];

            await using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = $"""
                INSERT INTO inbox_item_attachments ({AttachmentColumns})
                VALUES ($item_id, $attachment_id, $name, $content_type, $size_bytes, $sha256,
                        $local_path, $downloaded_at, $last_error, $sort_order);
                """;

            insert.Parameters.AddWithValue("$item_id", item.Id.ToString());
            insert.Parameters.AddWithValue("$attachment_id", attachment.Id.ToString());
            insert.Parameters.AddWithValue("$name", attachment.Name);
            insert.Parameters.AddWithValue("$content_type", attachment.ContentType);
            insert.Parameters.AddWithValue("$size_bytes", attachment.SizeBytes);
            insert.Parameters.AddWithValue("$sha256", attachment.Sha256);
            insert.Parameters.AddWithValue("$local_path", Nullable(attachment.LocalPath));
            insert.Parameters.AddWithValue("$downloaded_at", Nullable(attachment.DownloadedAt is { } at ? WriteInstant(at) : null));
            insert.Parameters.AddWithValue("$last_error", Nullable(attachment.LastError));
            insert.Parameters.AddWithValue("$sort_order", order);

            await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<InboxItem?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        InboxItem? item;
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"SELECT {ItemColumns} FROM inbox_items WHERE id = $id;";
            command.Parameters.AddWithValue("$id", id.ToString());

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            item = await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadItem(reader) : null;
        }

        if (item is not null)
        {
            var attachments = await ReadAttachmentsAsync(connection, item.Id, cancellationToken).ConfigureAwait(false);
            if (attachments.TryGetValue(item.Id, out var files)) item.LoadAttachments(files);
        }

        return item;
    }

    /// <summary>The items among <paramref name="ids"/> that exist, with their
    /// files, over one connection: the ids go in as one JSON array parameter, so
    /// a batch of any size is one statement for the items and one for their
    /// attachments. No promised order.</summary>
    public async Task<IReadOnlyList<InboxItem>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0) return [];

        var idsJson = SqliteJsonColumns.Write<string>([.. ids.Select(id => id.ToString())]);

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        var items = new List<InboxItem>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = $"SELECT {ItemColumns} FROM inbox_items WHERE id IN (SELECT value FROM json_each($ids));";
            command.Parameters.AddWithValue("$ids", idsJson);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                items.Add(ReadItem(reader));
            }
        }

        if (items.Count == 0) return items;

        var attachments = await ReadAttachmentsAsync(connection, idsJson, cancellationToken).ConfigureAwait(false);
        foreach (var item in items)
        {
            if (attachments.TryGetValue(item.Id, out var files)) item.LoadAttachments(files);
        }

        return items;
    }

    /// <summary>Every attachment row, or one item's, grouped by item and in the
    /// order they were recorded. One read for a whole list, rather than one per
    /// item: the inbox is read whole on every reload.</summary>
    private static async Task<Dictionary<Guid, List<InboxAttachment>>> ReadAttachmentsAsync(
        SqliteConnection connection,
        Guid? itemId,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = itemId is null
            ? $"SELECT {AttachmentColumns} FROM inbox_item_attachments ORDER BY item_id, sort_order;"
            : $"SELECT {AttachmentColumns} FROM inbox_item_attachments WHERE item_id = $item_id ORDER BY sort_order;";
        if (itemId is { } id) command.Parameters.AddWithValue("$item_id", id.ToString());

        return await ReadAttachmentRowsAsync(command, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The attachment rows of the items whose ids <paramref name="idsJson"/>
    /// lists as a JSON array — a batch's files, and nobody else's.</summary>
    private static async Task<Dictionary<Guid, List<InboxAttachment>>> ReadAttachmentsAsync(
        SqliteConnection connection,
        string idsJson,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            $"SELECT {AttachmentColumns} FROM inbox_item_attachments WHERE item_id IN (SELECT value FROM json_each($ids)) ORDER BY item_id, sort_order;";
        command.Parameters.AddWithValue("$ids", idsJson);

        return await ReadAttachmentRowsAsync(command, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Dictionary<Guid, List<InboxAttachment>>> ReadAttachmentRowsAsync(
        SqliteCommand command,
        CancellationToken cancellationToken)
    {
        var byItem = new Dictionary<Guid, List<InboxAttachment>>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var owner = Guid.Parse(reader.GetString(AttachmentCol.ItemId));
            if (!byItem.TryGetValue(owner, out var list)) byItem[owner] = list = [];

            list.Add(InboxAttachment.Load(
                Guid.Parse(reader.GetString(AttachmentCol.AttachmentId)),
                reader.GetString(AttachmentCol.Name),
                reader.GetString(AttachmentCol.ContentType),
                reader.GetInt64(AttachmentCol.SizeBytes),
                reader.GetString(AttachmentCol.Sha256),
                Text(reader, AttachmentCol.LocalPath),
                Text(reader, AttachmentCol.DownloadedAt) is { } at ? ParseInstant(at) : null,
                Text(reader, AttachmentCol.LastError)));
        }

        return byItem;
    }

    public Task<IReadOnlyList<InboxItem>> ListAsync(CancellationToken cancellationToken = default) =>
        // Newest capture first, every status: the pane slices by status itself.
        ReadItemsAsync($"SELECT {ItemColumns} FROM inbox_items ORDER BY captured_at DESC;", cancellationToken);

    public Task<IReadOnlyList<InboxItem>> ListPendingReplicaAckAsync(CancellationToken cancellationToken = default) =>
        ReadItemsAsync(
            $"SELECT {ItemColumns} FROM inbox_items WHERE replica_ack_pending = 1 ORDER BY updated_at;",
            cancellationToken);

    public async Task DeleteAsync(InboxItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!item.Deleted) throw new ArgumentException("Only an item Delete() has run on is removed.", nameof(item));

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        // One transaction, so the item never goes without its acknowledgement
        // staying behind when it owes one. It names the current change set (local
        // ADR 0071 §2), so the delete trigger files the item's before-image under it.
        await using var journal = await ChangeSetTransaction
            .BeginAsync(connection, requireTransaction: true, cancellationToken)
            .ConfigureAwait(false);
        var transaction = journal.Transaction!;
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM inbox_item_attachments WHERE item_id = $id;
            DELETE FROM inbox_items WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$id", item.Id.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        if (item.ReplicaAckPending)
        {
            await using var keep = connection.CreateCommand();
            keep.Transaction = transaction;
            keep.CommandText = """
                INSERT INTO inbox_deleted_captures (id, title, captured_at, deleted_at, kind)
                VALUES ($id, $title, $captured_at, $deleted_at, $kind)
                ON CONFLICT(id) DO UPDATE SET deleted_at = excluded.deleted_at, kind = excluded.kind;
                """;
            keep.Parameters.AddWithValue("$id", item.Id.ToString());
            keep.Parameters.AddWithValue("$title", item.Title);
            keep.Parameters.AddWithValue("$captured_at", WriteInstant(item.CapturedAt));
            keep.Parameters.AddWithValue("$deleted_at", WriteInstant(item.UpdatedAt));
            // The kind decides which document the tombstone is written as: a
            // note's goes out as a note, so the phone's Notes list drops it.
            keep.Parameters.AddWithValue("$kind", item.KindSlug);
            await keep.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        // A note is remembered too, wherever it was made: the phone may push an
        // edit it made before it heard of the deletion, and that must not make
        // the note again once the tombstone above has been sent and forgotten.
        if (!item.ReplicaBacked || item.IsNote)
        {
            // A feed offers the entry again on its next run; the id is what
            // keeps the deletion from being undone by it.
            await using var dismiss = connection.CreateCommand();
            dismiss.Transaction = transaction;
            dismiss.CommandText = """
                INSERT INTO inbox_dismissed_captures (id, deleted_at)
                VALUES ($id, $deleted_at)
                ON CONFLICT(id) DO UPDATE SET deleted_at = excluded.deleted_at;
                """;
            dismiss.Parameters.AddWithValue("$id", item.Id.ToString());
            dismiss.Parameters.AddWithValue("$deleted_at", WriteInstant(item.UpdatedAt));
            await dismiss.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await journal.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<InboxDeletedCapture>> ListDeletedCapturesAsync(CancellationToken cancellationToken = default) =>
        await ReadDeletedCapturesAsync(
            "SELECT id, title, captured_at, deleted_at, kind FROM inbox_deleted_captures ORDER BY deleted_at;",
            id: null,
            cancellationToken).ConfigureAwait(false);

    public async Task<InboxDeletedCapture?> GetDeletedCaptureAsync(Guid id, CancellationToken cancellationToken = default) =>
        (await ReadDeletedCapturesAsync(
            "SELECT id, title, captured_at, deleted_at, kind FROM inbox_deleted_captures WHERE id = $id;",
            id,
            cancellationToken).ConfigureAwait(false)).FirstOrDefault();

    public async Task RememberDeletedCaptureAsync(InboxDeletedCapture capture, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(capture);

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO inbox_deleted_captures (id, title, captured_at, deleted_at, kind)
            VALUES ($id, $title, $captured_at, $deleted_at, $kind)
            ON CONFLICT(id) DO UPDATE SET deleted_at = excluded.deleted_at, kind = excluded.kind;
            """;
        command.Parameters.AddWithValue("$id", capture.Id.ToString());
        command.Parameters.AddWithValue("$title", capture.Title);
        command.Parameters.AddWithValue("$captured_at", WriteInstant(capture.CapturedAt));
        command.Parameters.AddWithValue("$deleted_at", WriteInstant(capture.DeletedAt));
        command.Parameters.AddWithValue("$kind", Nullable(capture.Kind));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ForgetDeletedCaptureAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM inbox_deleted_captures WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> WasDismissedAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM inbox_dismissed_captures WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
    }

    private async Task<IReadOnlyList<InboxDeletedCapture>> ReadDeletedCapturesAsync(
        string sql,
        Guid? id,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (id is { } value) command.Parameters.AddWithValue("$id", value.ToString());

        var captures = new List<InboxDeletedCapture>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            captures.Add(new InboxDeletedCapture(
                Guid.Parse(reader.GetString(0)),
                reader.GetString(1),
                ParseInstant(reader.GetString(2)),
                ParseInstant(reader.GetString(3)),
                reader.IsDBNull(4) ? null : reader.GetString(4)));
        }

        return captures;
    }

    private async Task<IReadOnlyList<InboxItem>> ReadItemsAsync(string sql, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        var items = new List<InboxItem>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                items.Add(ReadItem(reader));
            }
        }

        var attachments = await ReadAttachmentsAsync(connection, itemId: null, cancellationToken).ConfigureAwait(false);
        foreach (var item in items)
        {
            if (attachments.TryGetValue(item.Id, out var files)) item.LoadAttachments(files);
        }

        return items;
    }

    // --- Lists and groups ---------------------------------------------------

    public async Task<IReadOnlyList<InboxList>> ListListsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {ListColumns} FROM inbox_lists ORDER BY sort_order, name COLLATE NOCASE;";

        var lists = new List<InboxList>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            lists.Add(ReadList(reader));
        }

        return lists;
    }

    public async Task<IReadOnlyList<InboxGroup>> ListGroupsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {GroupColumns} FROM inbox_groups ORDER BY sort_order, name COLLATE NOCASE;";

        var groups = new List<InboxGroup>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            groups.Add(ReadGroup(reader));
        }

        return groups;
    }

    public async Task SaveListAsync(InboxList list, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(list);

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO inbox_lists ({ListColumns})
            VALUES ($id, $name, $group_id, $sort_order, $created_at, $updated_at)
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name,
                group_id = excluded.group_id,
                sort_order = excluded.sort_order,
                created_at = excluded.created_at,
                updated_at = excluded.updated_at;
            """;

        command.Parameters.AddWithValue("$id", list.Id.ToString());
        command.Parameters.AddWithValue("$name", list.Name);
        command.Parameters.AddWithValue("$group_id", Nullable(list.GroupId?.ToString()));
        command.Parameters.AddWithValue("$sort_order", list.Order);
        command.Parameters.AddWithValue("$created_at", WriteInstant(list.CreatedAt));
        command.Parameters.AddWithValue("$updated_at", WriteInstant(list.UpdatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteListAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM inbox_lists WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveGroupAsync(InboxGroup group, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(group);

        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO inbox_groups ({GroupColumns})
            VALUES ($id, $name, $sort_order, $created_at, $updated_at)
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name,
                sort_order = excluded.sort_order,
                created_at = excluded.created_at,
                updated_at = excluded.updated_at;
            """;

        command.Parameters.AddWithValue("$id", group.Id.ToString());
        command.Parameters.AddWithValue("$name", group.Name);
        command.Parameters.AddWithValue("$sort_order", group.Order);
        command.Parameters.AddWithValue("$created_at", WriteInstant(group.CreatedAt));
        command.Parameters.AddWithValue("$updated_at", WriteInstant(group.UpdatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteGroupAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM inbox_groups WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    // --- Schema -------------------------------------------------------------

    /// <summary>Creates the database and the inbox tables if they are not
    /// there yet. Called on the way into every operation; the setup itself runs
    /// only on a file not yet stamped with this <see cref="Schema"/>, for the
    /// reasons <see cref="SqliteSchema.OpenAsync"/> gives.</summary>
    private static Task<SqliteConnection> OpenAsync(string databasePath, CancellationToken cancellationToken) =>
        SqliteJournal.OpenJournalledAsync(databasePath, Schema, JournalSchema, cancellationToken);

    /// <summary>The triggers that write an <c>inbox-item</c> revision for every insert
    /// into, update of and delete from <c>inbox_items</c> (local ADR 0071 §2), the
    /// before-image keyed by every column <see cref="ItemColumns"/> names. An item is
    /// deleted outright, with no tombstone, so the delete is journalled too: restoring
    /// it writes the row back. The attachment rows are the files' bookkeeping and are
    /// not journalled, so a restored item comes back without the attachments the delete
    /// removed.</summary>
    internal static readonly SqliteSchemaDefinition JournalSchema = new(
        owner: "journal:inbox_items",
        ddl: SqliteJournal.Triggers("inbox_items", InboxItemKind, ItemColumnNames, journalDeletes: true));

    /// <summary>What <c>revisions.document_kind</c> calls an inbox item.</summary>
    internal const string InboxItemKind = "inbox-item";

    private static IReadOnlyList<string> ItemColumnNames =>
        ItemColumns.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    // --- Restoring (local ADR 0071 §4) ----------------------------------------

    /// <summary>The item a before-image holds, read as a stored row is, or null when the
    /// image does not read as one — an older shape, or one written by hand.</summary>
    internal static async Task<InboxItem?> ReadBeforeImageAsync(
        SqliteConnection connection,
        string beforeJson,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT " + string.Join(", ", ItemColumnNames.Select(column => $"json_extract($image, '$.{column}')")) + ";";
        command.Parameters.AddWithValue("$image", beforeJson);

        try
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadItem(reader) : null;
        }
        catch (Exception exception) when (exception is FormatException or InvalidCastException or SqliteException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The before-image's item, for a restore's plan; null when it does not
    /// read as one.</summary>
    internal async Task<InboxItem?> ReadBeforeImageAsync(string beforeJson, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        return await ReadBeforeImageAsync(connection, beforeJson, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Takes the item back to <paramref name="beforeJson"/>, the before-image a change
    /// set left, while its row still holds the stamp <paramref name="held"/>. True when
    /// it wrote.
    /// <para>
    /// The item's own ways back come first, because they settle the replica's side: a
    /// route the change set made is undone through <see cref="InboxItem.ReturnFromBacklog"/>
    /// and an archive through <see cref="InboxItem.Restore"/>, each of which withdraws the
    /// acknowledgement and stamps the reopening. Any other change gets the prior row back
    /// as it was, its files and its replica bookkeeping kept as they stand now, stamped
    /// past the version held; a note's text change, or a deleted note written back, is
    /// pushed to the phone again.
    /// </para>
    /// </summary>
    internal async Task<bool> WriteBackAsync(string beforeJson, string? held, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(beforeJson);

        InboxItem? prior;
        await using (var connection = await OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false))
        {
            prior = await ReadBeforeImageAsync(connection, beforeJson, cancellationToken).ConfigureAwait(false);
        }

        if (prior is null) return false;

        var current = await GetAsync(prior.Id, cancellationToken).ConfigureAwait(false);
        var stamp = current is null || now > current.UpdatedAt ? now : current.UpdatedAt.AddTicks(1);

        InboxItem written;
        if (current is not null && current.IsRouted && !prior.IsRouted)
        {
            // Routed is checked just above, so a refusal is a defect in that check.
            _ = current.ReturnFromBacklog(stamp) switch
            {
                Ok => true,
                Error refused => throw new InvalidOperationException($"Writing back item {current.Id} refused its return from the backlog: {refused}"),
                Failure { Error: var refused } => throw new InvalidOperationException($"Writing back item {current.Id} refused its return from the backlog: {refused}"),
            };
            written = current;
        }
        else if (current is not null && current.Status is InboxStatus.Archived && prior.Status is not InboxStatus.Archived && !current.IsRouted)
        {
            // Archived and not routed is checked just above, as for the return.
            _ = current.Restore(stamp) switch
            {
                Ok => true,
                Error refused => throw new InvalidOperationException($"Writing back item {current.Id} refused its restore: {refused}"),
                Failure { Error: var refused } => throw new InvalidOperationException($"Writing back item {current.Id} refused its restore: {refused}"),
            };
            written = current;
        }
        else
        {
            if (current is not null) prior.LoadAttachments(current.Attachments);

            var textChanged = current is not null
                && (!string.Equals(current.Title, prior.Title, StringComparison.Ordinal)
                    || !string.Equals(current.BodyMd, prior.BodyMd, StringComparison.Ordinal));
            // A deleted note written back is pushed again too: the deletion's tombstone
            // may already have reached the phone, which then dropped the note.
            var pushNote = prior.IsNote && (textChanged || current is null);

            prior.LoadState(
                prior.Status,
                prior.DeferredUntil,
                prior.Routing,
                current?.ReplicaAckPending ?? prior.ReplicaAckPending,
                stamp,
                prior.DuplicateOf,
                prior.DuplicateOfTask,
                pushNote ? Later(stamp, current?.EditedAt ?? prior.EditedAt) : current?.EditedAt ?? prior.EditedAt,
                pushNote || (current?.NotePushPending ?? prior.NotePushPending),
                current?.RestoredAt ?? prior.RestoredAt);
            written = prior;
        }

        return await SaveIfHeldAsync(written, held, cancellationToken).ConfigureAwait(false);
    }

    /// <summary><paramref name="now"/>, or a tick past <paramref name="edited"/> when that is not earlier.</summary>
    private static DateTimeOffset Later(DateTimeOffset now, DateTimeOffset edited) => now > edited ? now : edited.AddTicks(1);

    internal static readonly SqliteSchemaDefinition Schema = new(
        owner: "inbox",
        ddl: """
            CREATE TABLE IF NOT EXISTS inbox_groups (
                id          TEXT PRIMARY KEY NOT NULL,
                name        TEXT NOT NULL,
                sort_order  INTEGER NOT NULL DEFAULT 0,
                created_at  TEXT NOT NULL,
                updated_at  TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS inbox_lists (
                id          TEXT PRIMARY KEY NOT NULL,
                name        TEXT NOT NULL,
                -- No foreign key on purpose: SQLite leaves FK enforcement off
                -- by default, and ungrouping is a handler write rather than a
                -- cascade the store may or may not run.
                group_id    TEXT NULL,
                sort_order  INTEGER NOT NULL DEFAULT 0,
                created_at  TEXT NOT NULL,
                updated_at  TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS inbox_items (
                -- The replica capture id when replica_backed = 1, so intake is
                -- idempotent by primary key.
                id                   TEXT PRIMARY KEY NOT NULL,
                title                TEXT NOT NULL,
                body_md              TEXT NOT NULL DEFAULT '',
                source_url           TEXT NULL,
                captured_at          TEXT NOT NULL,
                received_at          TEXT NOT NULL,
                status               TEXT NOT NULL,
                deferred_until       TEXT NULL,
                -- A CaptureKinds slug; one this build does not know is kept
                -- verbatim rather than rewritten to the nearest member.
                kind                 TEXT NOT NULL,
                channel              TEXT NOT NULL,
                person               TEXT NULL,
                tags                 TEXT NOT NULL DEFAULT '[]',
                repo_ids             TEXT NOT NULL DEFAULT '[]',
                list_id              TEXT NULL,
                routing_domain       TEXT NULL,
                routing_repo_ids     TEXT NOT NULL DEFAULT '[]',
                routing_task_ids     TEXT NOT NULL DEFAULT '[]',
                routed_at            TEXT NULL,
                replica_backed       INTEGER NOT NULL DEFAULT 0,
                replica_ack_pending  INTEGER NOT NULL DEFAULT 0,
                -- NOT NULL, unlike the tasks table's updated_at: that column
                -- was added to a populated table and had to tolerate null.
                -- These three ship with their tables, so no row has ever
                -- lacked one (local ADR 0006's asymmetry note).
                updated_at           TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_inbox_items_captured ON inbox_items (captured_at DESC);
            CREATE INDEX IF NOT EXISTS ix_inbox_items_list     ON inbox_items (list_id);
            CREATE INDEX IF NOT EXISTS ix_inbox_items_ack      ON inbox_items (replica_ack_pending);

            -- The files a capture arrived with (local ADR 0014), one row each.
            -- A table of its own added beside the others rather than a column
            -- on inbox_items: additive, so a database written before it
            -- simply has none (local ADR 0006). The first five columns are
            -- what the capture said and never change; the last three are
            -- this machine's copy.
            CREATE TABLE IF NOT EXISTS inbox_item_attachments (
                item_id        TEXT NOT NULL,
                attachment_id  TEXT NOT NULL,
                name           TEXT NOT NULL,
                content_type   TEXT NOT NULL,
                size_bytes     INTEGER NOT NULL,
                sha256         TEXT NOT NULL,
                local_path     TEXT NULL,
                downloaded_at  TEXT NULL,
                last_error     TEXT NULL,
                sort_order     INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (item_id, attachment_id)
            );

            -- What is left of a deleted replica-backed item until the phone
            -- has its tombstone (local ADR 0009): enough to rebuild the
            -- capture document, and nothing else. A table of its own, so the
            -- item row really is gone, and additive (local ADR 0006).
            CREATE TABLE IF NOT EXISTS inbox_deleted_captures (
                id           TEXT PRIMARY KEY NOT NULL,
                title        TEXT NOT NULL,
                captured_at  TEXT NOT NULL,
                deleted_at   TEXT NOT NULL
            );

            -- The id of a deleted item no replica stands behind — a feed's,
            -- an import's — so the source offering it again is not a new
            -- capture. Kept for good, and apart from the table above because
            -- the outbox drains that one and owes nobody anything for this.
            CREATE TABLE IF NOT EXISTS inbox_dismissed_captures (
                id           TEXT PRIMARY KEY NOT NULL,
                deleted_at   TEXT NOT NULL
            );
            """,

        // Columns added after inbox_items had rows. Every column above shipped
        // with its table; these arrive on a database written before them, so
        // each carries a default a row written then can stand on (local ADR 0006).
        columns:
        [
            new("inbox_items", "dismissed_suggestions", "TEXT NOT NULL DEFAULT '[]'"),
            new("inbox_items", "duplicate_of", "TEXT NULL"),
            new("inbox_items", "duplicate_of_task", "INTEGER NOT NULL DEFAULT 0"),

            // A note's own last-write-wins stamp (InboxItem.EditedAt). Null on a row
            // written before it, which reads as the row's updated_at.
            new("inbox_items", "edited_at", "TEXT NULL"),

            // A note this desktop changed and has not pushed yet (InboxItem.NotePushPending).
            new("inbox_items", "note_push_pending", "INTEGER NOT NULL DEFAULT 0"),

            // When the reader last took a decision back (InboxItem.RestoredAt). Null
            // on a row written before it, which reads as never reopened.
            new("inbox_items", "restored_at", "TEXT NULL"),

            // What an event page capture found (InboxItem.EventFacts), one JSON object.
            // Null on a row written before it, which reads as an item with none.
            new("inbox_items", "event_facts", "TEXT NULL"),

            // The knowledge event a route To Event made (RoutingTarget.EventId). Null on
            // every other route and on a row written before it.
            new("inbox_items", "routing_event_id", "TEXT NULL"),

            // Which kind of item a deleted capture was, so its tombstone goes out as
            // the document the phone holds it as. Null on a row written before it:
            // every such row was a plain capture.
            new("inbox_deleted_captures", "kind", "TEXT NULL"),
        ]);

    // --- Reading ------------------------------------------------------------

    /// <summary>Ordinals into the SELECT lists above. Named rather than inlined,
    /// and nested so the names cannot shadow the domain types they are called
    /// after.</summary>
    private static class Col
    {
        public const int Id = 0, Title = 1, BodyMd = 2, SourceUrl = 3, CapturedAt = 4, ReceivedAt = 5;
        public const int Status = 6, DeferredUntil = 7, Kind = 8, Channel = 9, Person = 10;
        public const int Tags = 11, RepoIds = 12, ListId = 13;
        public const int RoutingDomain = 14, RoutingRepoIds = 15, RoutingTaskIds = 16, RoutedAt = 17;
        public const int ReplicaBacked = 18, ReplicaAckPending = 19, UpdatedAt = 20, DismissedSuggestions = 21;
        public const int DuplicateOf = 22, DuplicateOfTask = 23, EditedAt = 24, NotePushPending = 25, RestoredAt = 26;
        public const int EventFacts = 27, RoutingEventId = 28;

        public const int ListName = 1, ListGroupId = 2, ListOrder = 3, ListCreatedAt = 4, ListUpdatedAt = 5;
        public const int GroupName = 1, GroupOrder = 2, GroupCreatedAt = 3, GroupUpdatedAt = 4;
    }

    /// <summary>Ordinals into <see cref="AttachmentColumns"/>.</summary>
    private static class AttachmentCol
    {
        public const int ItemId = 0, AttachmentId = 1, Name = 2, ContentType = 3, SizeBytes = 4, Sha256 = 5;
        public const int LocalPath = 6, DownloadedAt = 7, LastError = 8;
    }

    private static InboxItem ReadItem(IDataRecord row)
    {
        var slug = row.GetString(Col.Kind);

        var item = new InboxItem(
            Guid.Parse(row.GetString(Col.Id)),
            row.GetString(Col.Title),
            row.GetString(Col.BodyMd),
            Text(row, Col.SourceUrl),
            ParseInstant(row.GetString(Col.CapturedAt)),
            ParseInstant(row.GetString(Col.ReceivedAt)),
            InboxEnumMap.ParseKind(slug),
            new InboxSource(row.GetString(Col.Channel), Text(row, Col.Person)),
            row.GetInt32(Col.ReplicaBacked) != 0);

        // The slug as stored, which for an unknown kind differs from what the
        // constructor derived from the parsed member.
        item.SetKind(item.Kind, slug);
        // Loaded, not set: SetTags applies the rules a person's edit has to
        // pass, and a row written before a rule existed would fail it on read
        // and take every row in the list down with it.
        item.LoadTags(SqliteJsonColumns.Read<InboxTagPayload>(Text(row, Col.Tags))
            .Select(tag => new InboxTag(tag.Name, tag.Auto)));
        item.SetRepoIds(SqliteJsonColumns.Read<string>(Text(row, Col.RepoIds)));
        item.MoveToList(ParseGuid(Text(row, Col.ListId)));
        item.LoadDismissedSuggestions(SqliteJsonColumns.Read<string>(Text(row, Col.DismissedSuggestions)));

        RoutingTarget? routing = null;
        if (Text(row, Col.RoutingDomain) is { } domain && Text(row, Col.RoutedAt) is { } routedAt)
        {
            routing = new RoutingTarget(
                InboxEnumMap.ParseRoutingDomain(domain),
                SqliteJsonColumns.Read<string>(Text(row, Col.RoutingRepoIds)),
                [.. SqliteJsonColumns.Read<string>(Text(row, Col.RoutingTaskIds)).Select(Guid.Parse)],
                ParseInstant(routedAt),
                ParseGuid(Text(row, Col.RoutingEventId)));
        }

        item.LoadEventFacts(ReadEventFacts(Text(row, Col.EventFacts)));

        // LAST, and it has to be last: every setter above restamps UpdatedAt to
        // now, and the lifecycle fields go through here because the guarded
        // mutators refuse the transitions a stored row has already made.
        item.LoadState(
            InboxEnumMap.ParseStatus(row.GetString(Col.Status)),
            ParseDate(Text(row, Col.DeferredUntil)),
            routing,
            row.GetInt32(Col.ReplicaAckPending) != 0,
            ParseInstant(row.GetString(Col.UpdatedAt)),
            ParseGuid(Text(row, Col.DuplicateOf)),
            row.GetInt32(Col.DuplicateOfTask) != 0,
            Text(row, Col.EditedAt) is { } editedAt ? ParseInstant(editedAt) : null,
            row.GetInt32(Col.NotePushPending) != 0,
            Text(row, Col.RestoredAt) is { } restoredAt ? ParseInstant(restoredAt) : null);

        return item;
    }

    /// <summary>The <c>event_facts</c> column, or null for an item with none.</summary>
    private static string? WriteEventFacts(InboxEventFacts? facts) => facts is null
        ? null
        : JsonSerializer.Serialize(
            new InboxEventFactsPayload(DateOf(facts.Start), DateOf(facts.End), facts.Place, facts.PageUrl, facts.PageTitle),
            SqliteJsonColumns.Options);

    private static InboxEventDatePayload? DateOf(InboxEventDate? date) =>
        date is null ? null : new InboxEventDatePayload(date.Date, date.Time, date.Offset);

    /// <summary>Reads the <c>event_facts</c> column. A value that does not parse reads
    /// as no facts: one hand-edited row must cost its facts, not every read of the inbox.</summary>
    private static InboxEventFacts? ReadEventFacts(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            return JsonSerializer.Deserialize<InboxEventFactsPayload>(json, SqliteJsonColumns.Options) is { } payload
                ? new InboxEventFacts(DateOf(payload.Start), DateOf(payload.End), payload.Place, payload.Page, payload.PageTitle)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static InboxEventDate? DateOf(InboxEventDatePayload? date) =>
        date is null ? null : new InboxEventDate(date.Date, date.Time, date.Offset);

    private static InboxList ReadList(IDataRecord row)
    {
        var list = new InboxList(
            Guid.Parse(row.GetString(Col.Id)),
            row.GetString(Col.ListName),
            ParseGuid(Text(row, Col.ListGroupId)),
            row.GetInt32(Col.ListOrder),
            ParseInstant(row.GetString(Col.ListCreatedAt)));

        list.LoadStamps(ParseInstant(row.GetString(Col.ListUpdatedAt)));

        return list;
    }

    private static InboxGroup ReadGroup(IDataRecord row)
    {
        var group = new InboxGroup(
            Guid.Parse(row.GetString(Col.Id)),
            row.GetString(Col.GroupName),
            row.GetInt32(Col.GroupOrder),
            ParseInstant(row.GetString(Col.GroupCreatedAt)));

        group.LoadStamps(ParseInstant(row.GetString(Col.GroupUpdatedAt)));

        return group;
    }

    // --- Values -------------------------------------------------------------

    private static string? Text(IDataRecord row, int ordinal) =>
        row.IsDBNull(ordinal) ? null : row.GetString(ordinal);

    private static object Nullable(string? value) =>
        string.IsNullOrWhiteSpace(value) ? DBNull.Value : value;

    /// <summary>Round-trippable and UTC, the same format every stamp in this
    /// file uses, so lexical order in SQLite is chronological order.</summary>
    private static string WriteInstant(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseInstant(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static string? WriteDate(DateOnly? value) =>
        value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Invariant, because the database may have been written on
    /// another machine and a date is not the place to find out what culture that
    /// machine was set to.</summary>
    private static DateOnly? ParseDate(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static Guid? ParseGuid(string? value) => Guid.TryParse(value, out var id) ? id : null;
}
