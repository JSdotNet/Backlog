using Backlog.SharedKernel.Changes;
using Microsoft.Data.Sqlite;

namespace Backlog.Infrastructure.Sqlite.Changes;

/// <summary>
/// Restores a change set (local ADR 0071 §4) over the database in one folder: walks
/// its revisions newest first and writes each document back as a new, later save.
/// <para>
/// <b>A conflict is decided per document.</b> A document whose stamp no longer matches
/// the <c>after_updated_at</c> the change set left was changed since; it is kept as it
/// is unless the person chose to restore it anyway. The check runs again as each
/// document is written, and a task save is itself conditional on the version it was
/// read at, so a write that lands between the check and the save is kept too.
/// </para>
/// <para>
/// <b>Otherwise the prior document comes back, stamped now,</b> through the
/// <see cref="SqliteJournalledKind"/> its owner registered for its kind — a task through
/// the store the app writes, so the pane and the sync hear it; a goal, an impediment or
/// the roadmap plan as its prior stored document verbatim; an inbox item and a knowledge
/// event through their own repositories. What each kind does with a document the change
/// set created is the owner's: tombstoned where it has a tombstone, kept where it has
/// none, and the plan says which. A devbook subject state or a remark — JSON files
/// outside this database — goes back through the <see cref="IJournalledDocumentStore"/>
/// that keeps its kind. A kind nobody registered is kept.
/// </para>
/// <para>
/// The restore is a change set of its own, actor <see cref="ChangeActor.Person"/>,
/// labelled "Restore of &lt;label&gt;", and the restored change set's
/// <c>undone_by</c> points at it once it wrote anything.
/// </para>
/// </summary>
public sealed class SqliteChangeRestore : IChangeRestore
{
    private readonly string _rootDirectory;
    private readonly string _databasePath;
    private readonly TimeProvider _time;
    private readonly IReadOnlyList<SqliteJournalledKind> _kinds;
    private readonly IReadOnlyList<IJournalledDocumentStore> _stores;

    /// <summary>A restore over the database in <paramref name="rootDirectory"/>, writing
    /// the kinds kept in it through <paramref name="kinds"/> and those kept outside it
    /// through <paramref name="stores"/>.</summary>
    public SqliteChangeRestore(
        string rootDirectory,
        IEnumerable<SqliteJournalledKind> kinds,
        TimeProvider? time = null,
        IEnumerable<IJournalledDocumentStore>? stores = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        ArgumentNullException.ThrowIfNull(kinds);

        _rootDirectory = rootDirectory;
        _databasePath = SqliteDatabaseFile.PathFor(rootDirectory);
        _time = time ?? TimeProvider.System;
        _kinds = [.. kinds];
        _stores = [.. stores ?? []];
    }

    /// <summary>The kind kept in this database that answers <paramref name="kind"/>, or
    /// null.</summary>
    private SqliteJournalledKind? KindFor(string kind) =>
        _kinds.FirstOrDefault(owner => owner.Kinds.Contains(kind, StringComparer.Ordinal));

    /// <summary>The store outside this database that keeps <paramref name="kind"/>, or
    /// null.</summary>
    private IJournalledDocumentStore? StoreFor(string kind) =>
        _stores.FirstOrDefault(store => store.DocumentKinds.Contains(kind, StringComparer.Ordinal));

    public async Task<RestorePlan?> PlanAsync(Guid changeSetId, CancellationToken cancellationToken = default)
    {
        await using var connection = await SqliteJournal.OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);

        if (await ReadHeaderAsync(connection, changeSetId, cancellationToken).ConfigureAwait(false) is not { } header) return null;

        var steps = new List<RestoreStep>();
        foreach (var revision in await ReadRevisionsAsync(connection, changeSetId, cancellationToken).ConfigureAwait(false))
        {
            steps.Add(await StepAsync(connection, revision, cancellationToken).ConfigureAwait(false));
        }

        return new RestorePlan(changeSetId, header.Label, header.UndoneBy, steps);
    }

    public async Task<RestoreOutcome> RestoreAsync(
        Guid changeSetId,
        IReadOnlySet<DocumentKey> restoreAnyway,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(restoreAnyway);

        Header header;
        IReadOnlyList<Revision> revisions;
        await using (var connection = await SqliteJournal.OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false))
        {
            header = await ReadHeaderAsync(connection, changeSetId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"The change journal holds no change set {changeSetId}.");

            // Restored once already: a second restore would write over the first and
            // move undone_by off the change set that did it.
            if (header.UndoneBy is not null)
            {
                throw new InvalidOperationException("That change set has already been restored.");
            }

            revisions = await ReadRevisionsAsync(connection, changeSetId, cancellationToken).ConfigureAwait(false);
        }

        var restore = ChangeSet.Start(ChangeActor.Person, RestorePlan.RestoreLabelFor(header.Label), _time);
        var restored = 0;
        var kept = 0;
        var failed = 0;

        using (ChangeContext.Enter(restore))
        {
            foreach (var revision in revisions)
            {
                Applied applied;
                try
                {
                    applied = await ApplyAsync(revision, restoreAnyway.Contains(revision.Key), cancellationToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // Each document is its own save, so one that fails is left as it is
                    // and the rest go on: the outcome counts it apart from the kept
                    // ones, and undone_by below still records the documents written.
                    applied = Applied.Failed;
                }

                switch (applied)
                {
                    case Applied.Written: restored++; break;
                    case Applied.Kept: kept++; break;
                    default: failed++; break;
                }
            }
        }

        if (restored == 0) return new RestoreOutcome(null, restore.Label!, restored, kept, failed);

        await MarkUndoneAsync(changeSetId, restore.Id, cancellationToken).ConfigureAwait(false);
        return new RestoreOutcome(restore.Id, restore.Label!, restored, kept, failed);
    }

    /// <summary>What writing one revision back came to.</summary>
    private enum Applied
    {
        /// <summary>Written back, or tombstoned.</summary>
        Written,

        /// <summary>Left as it is by design: changed since, a kind a restore cannot
        /// write, or nothing left to take back.</summary>
        Kept,

        /// <summary>Meant to be written, and the write threw.</summary>
        Failed,
    }

    // --- Planning -----------------------------------------------------------

    private async Task<RestoreStep> StepAsync(SqliteConnection connection, Revision revision, CancellationToken cancellationToken)
    {
        var held = await HeldStampAsync(connection, revision.Key, cancellationToken).ConfigureAwait(false);
        var conflict = !string.Equals(held, revision.AfterUpdatedAt, StringComparison.Ordinal);

        if (KindFor(revision.Key.Kind) is { } kind)
        {
            return await kind.PlanAsync(connection, revision.Key, revision.Before, conflict, cancellationToken).ConfigureAwait(false);
        }

        if (StoreFor(revision.Key.Kind) is { } store)
        {
            return new RestoreStep(
                revision.Key,
                store.TitleOf(revision.Key, revision.Before) ?? revision.Key.Id,
                store.ActionFor(revision.Key, revision.Before),
                conflict);
        }

        return new RestoreStep(revision.Key, revision.Key.Id, RestoreAction.Unsupported, conflict);
    }

    // --- Writing ------------------------------------------------------------

    /// <summary>Writes one revision back, or keeps the document. A write that throws is
    /// left to the caller, which counts it failed.</summary>
    /// <remarks>Every write-back — a kind's own and a store's outside this database —
    /// answers false for a conflict it finds as it writes, or for nothing left to take
    /// back, so a false is kept. Only a write that throws is a failure.</remarks>
    private async Task<Applied> ApplyAsync(Revision revision, bool restoreAnyway, CancellationToken cancellationToken)
    {
        string? held;
        await using (var connection = await SqliteJournal.OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false))
        {
            held = await HeldStampAsync(connection, revision.Key, cancellationToken).ConfigureAwait(false);
        }

        if (!restoreAnyway && !string.Equals(held, revision.AfterUpdatedAt, StringComparison.Ordinal)) return Applied.Kept;

        if (KindFor(revision.Key.Kind) is { } kind)
        {
            return WrittenOrKept(await kind
                .RestoreAsync(new SqliteRestoreRequest(_rootDirectory, revision.Key, revision.Before, held, _time), cancellationToken)
                .ConfigureAwait(false));
        }

        if (StoreFor(revision.Key.Kind) is { } store)
        {
            return WrittenOrKept(store.ActionFor(revision.Key, revision.Before) is not RestoreAction.Unsupported
                && store.Restore(revision.Key, revision.Before, held));
        }

        return Applied.Kept;
    }

    private static Applied WrittenOrKept(bool written) => written ? Applied.Written : Applied.Kept;

    private async Task MarkUndoneAsync(Guid changeSetId, Guid restoreId, CancellationToken cancellationToken)
    {
        await using var connection = await SqliteJournal.OpenAsync(_databasePath, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE change_sets SET undone_by = $restore WHERE id = $id;";
        command.Parameters.AddWithValue("$restore", restoreId.ToString());
        command.Parameters.AddWithValue("$id", changeSetId.ToString());
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    // --- Reading ------------------------------------------------------------

    private static async Task<Header?> ReadHeaderAsync(SqliteConnection connection, Guid changeSetId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT label, undone_by FROM change_sets WHERE id = $id;";
        command.Parameters.AddWithValue("$id", changeSetId.ToString());

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;

        return new Header(
            reader.IsDBNull(0) ? null : reader.GetString(0),
            !reader.IsDBNull(1) && Guid.TryParse(reader.GetString(1), out var undoneBy) ? undoneBy : null);
    }

    /// <summary>The change set's revisions, newest first.</summary>
    private static async Task<IReadOnlyList<Revision>> ReadRevisionsAsync(SqliteConnection connection, Guid changeSetId, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT document_kind, document_id, before, after_updated_at FROM revisions
            WHERE change_set_id = $id
            ORDER BY sequence DESC;
            """;
        command.Parameters.AddWithValue("$id", changeSetId.ToString());

        var revisions = new List<Revision>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            revisions.Add(new Revision(
                new DocumentKey(reader.GetString(0), reader.GetString(1)),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3)));
        }

        return revisions;
    }

    /// <summary>The stamp the document's row holds now, as stored text, or null when
    /// there is no such row.</summary>
    private async Task<string?> HeldStampAsync(SqliteConnection connection, DocumentKey key, CancellationToken cancellationToken) =>
        KindFor(key.Kind) is { } kind ? await kind.HeldStampAsync(connection, key.Id, cancellationToken).ConfigureAwait(false)
        : StoreFor(key.Kind) is { } store ? store.HeldStamp(key)
        : null;

    private sealed record Header(string? Label, Guid? UndoneBy);

    private sealed record Revision(DocumentKey Key, string? Before, string? AfterUpdatedAt);

}

/// <summary>An <see cref="IChangeRestore"/> that follows a folder somebody can move,
/// the way <see cref="RootedSqliteChangeJournal"/> does. The kinds and the stores are
/// asked per restore, so the order the hosts register them in does not matter.</summary>
public sealed class RootedSqliteChangeRestore(
    Func<string> currentRootDirectory,
    Func<IEnumerable<SqliteJournalledKind>> kinds,
    Func<IEnumerable<IJournalledDocumentStore>>? stores = null) : IChangeRestore
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    private readonly Func<IEnumerable<SqliteJournalledKind>> _kinds = kinds ?? throw new ArgumentNullException(nameof(kinds));

    public Task<RestorePlan?> PlanAsync(Guid changeSetId, CancellationToken cancellationToken = default) =>
        Current.PlanAsync(changeSetId, cancellationToken);

    public Task<RestoreOutcome> RestoreAsync(Guid changeSetId, IReadOnlySet<DocumentKey> restoreAnyway, CancellationToken cancellationToken = default) =>
        Current.RestoreAsync(changeSetId, restoreAnyway, cancellationToken);

    private SqliteChangeRestore Current => new(_currentRootDirectory(), _kinds(), stores: stores?.Invoke());
}
