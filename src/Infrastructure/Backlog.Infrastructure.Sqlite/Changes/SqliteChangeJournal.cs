using System.Globalization;
using System.Text;
using System.Text.Json;
using Backlog.SharedKernel.Changes;
using Microsoft.Data.Sqlite;

namespace Backlog.Infrastructure.Sqlite.Changes;

/// <summary>
/// The change journal's read side (local ADR 0071 §2) over one database: the
/// <c>change_sets</c> newest first, and per change set the documents its
/// <c>revisions</c> name, each read as the text it was before and the text it is now.
/// <para>
/// Each revision reads the way the <see cref="SqliteJournalledKind"/> its owner
/// registered says — a task as its entry text, the same text the pane and
/// <c>read_item</c> show, so the two sides compare as a person reads an entry. A kind
/// with no text of its own, or none registered, is shown as its stored fields, one per
/// line.
/// </para>
/// </summary>
public sealed class SqliteChangeJournal(string databasePath, IEnumerable<SqliteJournalledKind>? kinds = null) : IChangeJournal
{
    private readonly string _databasePath = databasePath ?? throw new ArgumentNullException(nameof(databasePath));

    private readonly IReadOnlyList<SqliteJournalledKind> _kinds = [.. kinds ?? []];

    public Task<IReadOnlyList<ChangeSetEntry>> ListAsync(
        string? sessionId = null,
        int limit = 200,
        CancellationToken cancellationToken = default) =>
        QueryAsync(new ChangeSetQuery(SessionId: sessionId, Limit: limit), cancellationToken);

    public async Task<IReadOnlyList<ChangeSetEntry>> QueryAsync(
        ChangeSetQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var filters = new List<string>();
        var parameters = new Dictionary<string, object>(StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(query.SessionId))
        {
            filters.Add("c.session_id = $session_id COLLATE NOCASE");
            parameters["$session_id"] = query.SessionId.Trim();
        }

        if (!string.IsNullOrWhiteSpace(query.Caller))
        {
            filters.Add("c.caller = $caller COLLATE NOCASE");
            parameters["$caller"] = query.Caller.Trim();
        }

        // Compared as the round-trip text started_at is stored in, in UTC, the way the
        // retention prune compares its cutoff.
        if (query.Since is { } since)
        {
            filters.Add("c.started_at >= $since");
            parameters["$since"] = Instant(since);
        }

        if (query.Until is { } until)
        {
            filters.Add("c.started_at < $until");
            parameters["$until"] = Instant(until);
        }

        parameters["$limit"] = Math.Max(1, query.Limit);

        return await SelectAsync(
            filters.Count == 0 ? string.Empty : "WHERE " + string.Join(" AND ", filters),
            parameters,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<ChangeSetEntry?> FindAsync(Guid changeSetId, CancellationToken cancellationToken = default)
    {
        var found = await SelectAsync(
            "WHERE c.id = $id",
            new Dictionary<string, object>(StringComparer.Ordinal) { ["$id"] = changeSetId.ToString(), ["$limit"] = 1 },
            cancellationToken).ConfigureAwait(false);

        return found.Count == 0 ? null : found[0];
    }

    private static string Instant(DateTimeOffset at) =>
        at.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private async Task<IReadOnlyList<ChangeSetEntry>> SelectAsync(
        string where,
        IReadOnlyDictionary<string, object> parameters,
        CancellationToken cancellationToken)
    {
        await using var connection = await SqliteJournal.OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT c.id, c.actor_kind, c.caller, c.session_id, c.correlation_id, c.label, c.started_at,
                   (SELECT COUNT(*) FROM revisions r WHERE r.change_set_id = c.id),
                   c.undone_by
            FROM change_sets c
            {where}
            ORDER BY c.started_at DESC, c.rowid DESC
            LIMIT $limit;
            """;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);

        var entries = new List<ChangeSetEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            // A row a hand or an older build wrote with an id or a time this cannot
            // read is left out rather than failing the list.
            if (!Guid.TryParse(reader.GetString(0), out var id)
                || !DateTimeOffset.TryParse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var startedAt))
            {
                continue;
            }

            var changeSet = new ChangeSet(id, ChangeSet.FromWire(reader.GetString(1)), Text(reader, 5), startedAt)
            {
                Caller = Text(reader, 2),
                SessionId = Text(reader, 3),
                CorrelationId = Text(reader, 4),
                UndoneBy = Guid.TryParse(Text(reader, 8), out var undoneBy) ? undoneBy : null,
            };
            entries.Add(new ChangeSetEntry(changeSet, reader.GetInt32(7)));
        }

        return entries;
    }

    public async Task<IReadOnlyList<ChangedDocument>> ReadAsync(Guid changeSetId, CancellationToken cancellationToken = default)
    {
        await using var connection = await SqliteJournal.OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        var revisions = new List<(string Kind, string Id, string? Before)>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT document_kind, document_id, before FROM revisions
                WHERE change_set_id = $change_set_id
                ORDER BY sequence;
                """;
            command.Parameters.AddWithValue("$change_set_id", changeSetId.ToString());

            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                revisions.Add((reader.GetString(0), reader.GetString(1), Text(reader, 2)));
            }
        }

        var documents = new List<ChangedDocument>(revisions.Count);
        foreach (var (kind, id, before) in revisions)
        {
            var key = new DocumentKey(kind, id);
            documents.Add(_kinds.FirstOrDefault(owner => owner.Kinds.Contains(kind, StringComparer.Ordinal)) is { } owner
                ? await owner.DescribeAsync(connection, key, before, cancellationToken).ConfigureAwait(false)
                : SqliteJournalledKind.FieldsOf(key, before));
        }

        return documents;
    }

    /// <summary>A before-image's fields, one <c>name: value</c> per line in the order
    /// the image holds them; a null is an empty value. The image itself when it is
    /// not a JSON object.</summary>
    public static string Fields(string image)
    {
        try
        {
            using var document = JsonDocument.Parse(image);
            if (document.RootElement.ValueKind is not JsonValueKind.Object) return image;

            var lines = new StringBuilder();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (lines.Length > 0) lines.Append('\n');
                lines.Append(property.Name).Append(": ").Append(property.Value.ValueKind switch
                {
                    JsonValueKind.Null => string.Empty,
                    JsonValueKind.String => property.Value.GetString(),
                    _ => property.Value.GetRawText(),
                });
            }

            return lines.ToString();
        }
        catch (JsonException)
        {
            return image;
        }
    }

    /// <summary>The title a before-image holds, or null: its <c>title</c> — an inbox
    /// item's row — else the <c>title</c> inside its stored <c>document</c> — a knowledge
    /// event's or a goal's — else a devbook subject's key or a remark's chapter, as the
    /// file stores keep them.</summary>
    public static string? TitleOf(string? image)
    {
        if (image is null) return null;

        try
        {
            using var document = JsonDocument.Parse(image);
            var root = document.RootElement;
            if (root.ValueKind is not JsonValueKind.Object) return null;

            if (StringOf(root, "title") is { } title) return title;

            if (StringOf(root, "document") is { } stored) return TitleOf(stored);

            if (root.TryGetProperty("subject", out var subject) && subject.ValueKind is JsonValueKind.Object
                && StringOf(subject, "key") is { } key)
            {
                return StringOf(subject, "state") is { } state ? $"{key}: {state}" : key;
            }

            return root.TryGetProperty("annotation", out var annotation) && annotation.ValueKind is JsonValueKind.Object
                && StringOf(annotation, "chapterPath") is { } chapter
                    ? $"Remark on {chapter}"
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? StringOf(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? text
            : null;

    private static string? Text(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
}
