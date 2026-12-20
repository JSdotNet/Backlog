using System.Globalization;
using Backlog.SharedKernel.Changes;
using Microsoft.Data.Sqlite;

namespace Backlog.Infrastructure.Sqlite.Changes;

/// <summary>
/// A journalled kind kept as one stored <c>document</c> per row, with <c>id</c> and
/// <c>updated_at</c> beside it: its prior stored document comes back verbatim, stamped
/// past the one held (local ADR 0086 §9). A document the change set created is
/// tombstoned through <paramref name="tombstone"/> when the owner has one, and stays
/// otherwise, which the plan says.
/// </summary>
/// <param name="kinds">The <c>revisions.document_kind</c> values its rows are journalled
/// under — an older name kept beside the current one.</param>
/// <param name="table">The table; a compile-time constant of the owner's.</param>
/// <param name="schema">The owner's setup of <paramref name="table"/>.</param>
/// <param name="journal">The triggers that journal it, so the restore's write is
/// journalled too.</param>
/// <param name="hasCreatedAt">Whether the row keeps a <c>created_at</c>.</param>
/// <param name="untitled">What the step is called when neither document has a title;
/// the document's id when null.</param>
/// <param name="tombstone">The owner's tombstone, conditional on the stamp it is given;
/// null when the kind has none.</param>
public sealed class SqliteDocumentTableKind(
    IReadOnlyCollection<string> kinds,
    string table,
    SqliteSchemaDefinition schema,
    SqliteSchemaDefinition journal,
    bool hasCreatedAt,
    string? untitled = null,
    Func<SqliteRestoreRequest, Guid, CancellationToken, Task<bool>>? tombstone = null) : SqliteJournalledKind
{
    public override IReadOnlyCollection<string> Kinds { get; } = kinds ?? throw new ArgumentNullException(nameof(kinds));

    /// <summary>The table its rows live in.</summary>
    public string Table { get; } = table ?? throw new ArgumentNullException(nameof(table));

    public override async Task<string?> HeldStampAsync(SqliteConnection connection, string id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        // A renamed table is filled from its old name by its own setup (local ADR 0097 §12):
        // run it first, so a file no store has opened since the rename reads the row where
        // the restore will write it.
        await SqliteSchema.EnsureSetUpAsync(connection, schema, cancellationToken).ConfigureAwait(false);

        return await UpdatedAtAsync(connection, Table, id, cancellationToken).ConfigureAwait(false);
    }

    public override async Task<RestoreStep> PlanAsync(
        SqliteConnection connection,
        DocumentKey key,
        string? before,
        bool conflict,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);

        var held = await HeldDocumentAsync(connection, key.Id, cancellationToken).ConfigureAwait(false);
        var prior = DocumentOf(before);

        var action = before is null
            ? tombstone is not null && Guid.TryParse(key.Id, out _) ? RestoreAction.Tombstone : RestoreAction.Unsupported
            : prior is not null ? RestoreAction.Revert : RestoreAction.Unsupported;

        var title = TitleOf(held) ?? TitleOf(prior) ?? untitled ?? key.Id;

        return new RestoreStep(key, title, action, conflict);
    }

    public override async Task<bool> RestoreAsync(SqliteRestoreRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Before is null)
        {
            // The tombstone is conditional on the stamp just checked.
            return tombstone is not null
                && Guid.TryParse(request.Key.Id, out var id)
                && await tombstone(request, id, cancellationToken).ConfigureAwait(false);
        }

        return DocumentOf(request.Before) is { } document
            && await WriteDocumentAsync(request, document, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes <paramref name="document"/> back, stamped now — or one tick past
    /// the held stamp when the clock says otherwise — and only while the row still holds
    /// the held stamp. False when the statement landed no row: the row moved off it since
    /// the check, a conflict the caller keeps.</summary>
    private async Task<bool> WriteDocumentAsync(SqliteRestoreRequest request, string document, CancellationToken cancellationToken)
    {
        await using var connection = await SqliteJournal
            .OpenJournalledAsync(request.DatabasePath, schema, journal, cancellationToken).ConfigureAwait(false);

        var stamp = request.Time.GetUtcNow();
        if (request.Held is not null
            && DateTimeOffset.TryParse(request.Held, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var heldStamp)
            && stamp <= heldStamp)
        {
            stamp = heldStamp.AddTicks(1);
        }

        var stampText = stamp.ToString("O", CultureInfo.InvariantCulture);

        await using var transaction = await ChangeSetTransaction.BeginAsync(connection, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction.Transaction;

        if (request.Held is null)
        {
            command.CommandText = hasCreatedAt
                ? $"INSERT OR IGNORE INTO {Table} (id, document, created_at, updated_at) VALUES ($id, $document, $created_at, $updated_at);"
                : $"INSERT OR IGNORE INTO {Table} (id, document, updated_at) VALUES ($id, $document, $updated_at);";
            if (hasCreatedAt) command.Parameters.AddWithValue("$created_at", FieldOf(request.Before, "created_at") ?? stampText);
        }
        else
        {
            command.CommandText = $"UPDATE {Table} SET document = $document, updated_at = $updated_at WHERE id = $id AND updated_at = $held;";
            command.Parameters.AddWithValue("$held", request.Held);
        }

        command.Parameters.AddWithValue("$id", request.Key.Id);
        command.Parameters.AddWithValue("$document", document);
        command.Parameters.AddWithValue("$updated_at", stampText);

        if (await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 0) return false;

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<string?> HeldDocumentAsync(SqliteConnection connection, string id, CancellationToken cancellationToken)
    {
        if (!await TableExistsAsync(connection, Table, cancellationToken).ConfigureAwait(false)) return null;

        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT document FROM {Table} WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
    }

    /// <summary>The stored document a before-image holds, or null.</summary>
    private static string? DocumentOf(string? before) => FieldOf(before, "document");

    private static string? TitleOf(string? document) => FieldOf(document, "title") is { Length: > 0 } title ? title : null;
}
