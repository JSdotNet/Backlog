using System.Text.Json;

using Backlog.Mobile.UI.Storage;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;

using Microsoft.Data.Sqlite;

namespace Backlog.Mobile.UI.Notifications;

/// <summary>
/// <see cref="INotificationViewStore"/> in the device's SQLite file, beside the outbox and the
/// other views: its own tables, the same file. Each record is kept whole as JSON, so a field
/// this build does not know is carried rather than dropped. Unpooled, like the device store: a
/// connection per call.
/// </summary>
public sealed class SqliteNotificationViewStore : INotificationViewStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly SqliteViewMapping<NotificationChangeRecord> Mapping = new(
        row => row.Change.Id,
        [new("record", "TEXT NOT NULL", row => JsonSerializer.Serialize(row, Json))],
        reader => Deserialize<NotificationChangeRecord>(reader.GetString(1)));

    private readonly SqliteViewStore<NotificationChangeRecord> _view;

    public SqliteNotificationViewStore(string databasePath)
    {
        _view = new SqliteViewStore<NotificationChangeRecord>(databasePath, "notification", Mapping);

        using var connection = _view.Open();
        using var command = connection.CreateCommand();

        // Additive only, as every table in this file is: the file outlives every build of the app.
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS notification_reply_sent (
                id       TEXT NOT NULL PRIMARY KEY,
                sent_at  TEXT NOT NULL,
                reply    TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS notification_dismissed (
                id          TEXT NOT NULL PRIMARY KEY,
                updated_at  TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS notification_hidden (
                id         TEXT NOT NULL PRIMARY KEY,
                hidden_at  TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<NotificationChangeRecord> ReadRows() => _view.ReadRows();

    public string? ReadCursor() => _view.ReadCursor();

    public Task SaveAsync(IReadOnlyList<NotificationChangeRecord> rows, string? cursor = null, CancellationToken cancellationToken = default) =>
        _view.SaveAsync(rows, cursor, alsoWrite: null, cancellationToken);

    public Task ResetCursorAsync(CancellationToken cancellationToken = default) =>
        _view.ResetCursorAsync(cancellationToken);

    public IReadOnlyList<NotificationReplyPost> ReadSentReplies()
    {
        using var connection = _view.Open();
        using var command = connection.CreateCommand();

        command.CommandText = "SELECT reply FROM notification_reply_sent ORDER BY sent_at, id";

        using var reader = command.ExecuteReader();
        var replies = new List<NotificationReplyPost>();

        while (reader.Read())
        {
            if (Deserialize<NotificationReplyPost>(reader.GetString(0)) is { } reply) replies.Add(reply);
        }

        return replies;
    }

    public async Task AddSentReplyAsync(NotificationReplyPost reply, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reply);

        await using var connection = _view.Open();
        await using var command = connection.CreateCommand();

        command.CommandText = """
            INSERT INTO notification_reply_sent (id, sent_at, reply) VALUES ($id, $sentAt, $reply)
            ON CONFLICT (id) DO NOTHING
            """;
        command.Parameters.AddWithValue("$id", reply.Id.ToString());
        command.Parameters.AddWithValue("$sentAt", SqliteInstant.Format(reply.RepliedAt));
        command.Parameters.AddWithValue("$reply", JsonSerializer.Serialize(reply, Json));

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task RemoveSentReplyAsync(Guid replyId, CancellationToken cancellationToken = default)
    {
        await using var connection = _view.Open();
        await using var command = connection.CreateCommand();

        command.CommandText = "DELETE FROM notification_reply_sent WHERE id = $id";
        command.Parameters.AddWithValue("$id", replyId.ToString());

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public IReadOnlyDictionary<Guid, DateTimeOffset> ReadDismissed()
    {
        using var connection = _view.Open();
        using var command = connection.CreateCommand();

        command.CommandText = "SELECT id, updated_at FROM notification_dismissed";

        using var reader = command.ExecuteReader();
        var dismissed = new Dictionary<Guid, DateTimeOffset>();

        while (reader.Read())
        {
            if (Guid.TryParse(reader.GetString(0), out var id)) dismissed[id] = SqliteInstant.Parse(reader.GetString(1));
        }

        return dismissed;
    }

    public async Task AddDismissedAsync(Guid notificationId, DateTimeOffset updatedAt, CancellationToken cancellationToken = default)
    {
        await using var connection = _view.Open();
        await using var command = connection.CreateCommand();

        command.CommandText = """
            INSERT INTO notification_dismissed (id, updated_at) VALUES ($id, $updatedAt)
            ON CONFLICT (id) DO UPDATE SET updated_at = excluded.updated_at
            """;
        command.Parameters.AddWithValue("$id", notificationId.ToString());
        command.Parameters.AddWithValue("$updatedAt", SqliteInstant.Format(updatedAt));

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public IReadOnlySet<Guid> ReadHidden()
    {
        using var connection = _view.Open();
        using var command = connection.CreateCommand();

        command.CommandText = "SELECT id FROM notification_hidden";

        using var reader = command.ExecuteReader();
        var hidden = new HashSet<Guid>();

        while (reader.Read())
        {
            if (Guid.TryParse(reader.GetString(0), out var id)) hidden.Add(id);
        }

        return hidden;
    }

    public Task AddHiddenAsync(IReadOnlyCollection<Guid> notificationIds, DateTimeOffset hiddenAt, CancellationToken cancellationToken = default) =>
        WriteHiddenAsync(
            "INSERT INTO notification_hidden (id, hidden_at) VALUES ($id, $hiddenAt) ON CONFLICT (id) DO NOTHING",
            notificationIds,
            command => command.Parameters.AddWithValue("$hiddenAt", SqliteInstant.Format(hiddenAt)),
            cancellationToken);

    public Task RemoveHiddenAsync(IReadOnlyCollection<Guid> notificationIds, CancellationToken cancellationToken = default) =>
        WriteHiddenAsync("DELETE FROM notification_hidden WHERE id = $id", notificationIds, prepare: null, cancellationToken);

    /// <summary>Runs <paramref name="sql"/> once per id, in one transaction.</summary>
    private async Task WriteHiddenAsync(
        string sql,
        IReadOnlyCollection<Guid> notificationIds,
        Action<SqliteCommand>? prepare,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notificationIds);

        await using var connection = _view.Open();
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
        await using var command = connection.CreateCommand();

        command.Transaction = transaction;
        command.CommandText = sql;
        prepare?.Invoke(command);
        var id = command.Parameters.Add("$id", SqliteType.Text);

        foreach (var notificationId in notificationIds)
        {
            id.Value = notificationId.ToString();
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>A row this build cannot read is passed over rather than failing the list.</summary>
    private static T? Deserialize<T>(string json) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
