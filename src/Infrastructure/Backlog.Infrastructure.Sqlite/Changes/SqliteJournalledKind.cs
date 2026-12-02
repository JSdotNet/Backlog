using System.Text.Json;
using Backlog.SharedKernel.Changes;
using Microsoft.Data.Sqlite;

namespace Backlog.Infrastructure.Sqlite.Changes;

/// <summary>
/// What one owner's journalled table tells the change journal about its rows (local ADR
/// 0071 §2 and §4): the stamp a row holds now, how a revision of it reads, and how a
/// restore writes it back.
/// <para>
/// The journal itself is shared and knows no bounded context (local ADR 0074 §1): its
/// tables hold a <c>document_kind</c>, and each context's adapter registers the kinds
/// it owns as one of these. A kind nobody registered reads as its stored fields and is
/// never restored.
/// </para>
/// </summary>
public abstract class SqliteJournalledKind
{
    /// <summary>The <c>revisions.document_kind</c> values this answers.</summary>
    public abstract IReadOnlyCollection<string> Kinds { get; }

    /// <summary>The stamp the document's row holds now, as stored text, or null when
    /// there is no such row — or no table yet, on a file the owner never wrote.</summary>
    public abstract Task<string?> HeldStampAsync(SqliteConnection connection, string id, CancellationToken cancellationToken);

    /// <summary>How the journal shows one revision. Its stored fields, one per line, by
    /// default; a kind with a text of its own reads as that.</summary>
    public virtual Task<ChangedDocument> DescribeAsync(
        SqliteConnection connection,
        DocumentKey key,
        string? before,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        return Task.FromResult(FieldsOf(key, before));
    }

    /// <summary>What a restore would do with one revision.</summary>
    public abstract Task<RestoreStep> PlanAsync(
        SqliteConnection connection,
        DocumentKey key,
        string? before,
        bool conflict,
        CancellationToken cancellationToken);

    /// <summary>Writes one revision back. True when written; false when kept — changed
    /// since, as the write found it, or nothing left to take back. A write that throws
    /// is counted failed by the caller.</summary>
    public abstract Task<bool> RestoreAsync(SqliteRestoreRequest request, CancellationToken cancellationToken);

    /// <summary>A revision shown as its stored fields.</summary>
    public static ChangedDocument FieldsOf(DocumentKey key, string? before)
    {
        ArgumentNullException.ThrowIfNull(key);
        return new ChangedDocument(
            key.Kind,
            key.Id,
            SqliteChangeJournal.TitleOf(before) ?? key.Id,
            before is null ? null : SqliteChangeJournal.Fields(before),
            null);
    }

    /// <summary>Whether <paramref name="table"/> is in the file yet.</summary>
    public static async Task<bool> TableExistsAsync(SqliteConnection connection, string table, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = $name;";
        command.Parameters.AddWithValue("$name", table);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
    }

    /// <summary>The <c>updated_at</c> of the row <paramref name="id"/> in
    /// <paramref name="table"/>, or null when there is no such row or table.
    /// <paramref name="table"/> is a compile-time constant of the owner's.</summary>
    public static async Task<string?> UpdatedAtAsync(SqliteConnection connection, string table, string id, CancellationToken cancellationToken)
    {
        if (!await TableExistsAsync(connection, table, cancellationToken).ConfigureAwait(false)) return null;

        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT updated_at FROM {table} WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
    }

    /// <summary>The string <paramref name="field"/> of a JSON object — a before-image's
    /// column or a stored document's property — or null.</summary>
    public static string? FieldOf(string? image, string field)
    {
        if (image is null) return null;

        try
        {
            using var parsed = JsonDocument.Parse(image);
            return parsed.RootElement.ValueKind is JsonValueKind.Object
                && parsed.RootElement.TryGetProperty(field, out var value)
                && value.ValueKind is JsonValueKind.String
                    ? value.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>One revision a restore writes back: into the database under
/// <paramref name="RootDirectory"/>, the document <paramref name="Key"/> as it was
/// (<paramref name="Before"/>, null when the change set created it), conditional on the
/// row still holding <paramref name="Held"/>, stamped by <paramref name="Time"/>.</summary>
public sealed record SqliteRestoreRequest(
    string RootDirectory,
    DocumentKey Key,
    string? Before,
    string? Held,
    TimeProvider Time)
{
    /// <summary>The database file the restore writes.</summary>
    public string DatabasePath => SqliteDatabaseFile.PathFor(RootDirectory);
}
