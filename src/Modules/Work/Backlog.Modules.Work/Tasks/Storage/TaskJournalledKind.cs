using Backlog.Infrastructure.Sqlite;
using Backlog.Infrastructure.Sqlite.Changes;
using Backlog.Modules.Work.Tasks;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Changes;
using Backlog.SharedKernel.Handlers;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Work.Plans.Storage;
using Backlog.Modules.Work.Storage;

namespace Backlog.Modules.Work.Tasks.Storage;

/// <summary>
/// The <c>tasks</c> table as the change journal reads and restores it (local ADR 0086 §7 and §9).
/// A task reads as its entry text, the text the pane and <c>read_item</c> show. A restore saves the
/// before-image through <see cref="ITaskRepository"/> after
/// <see cref="Tasks.Domain.TaskItem.Supersede"/> stamps it later than the version it
/// replaces; a task the change set created is tombstoned, so the deletion travels.
/// </summary>
/// <param name="tasks">The head's task store.</param>
/// <param name="scopes">Where the handlers of a restored task's events are resolved: a restore runs in
/// no command. Null in a composition with none, where a restore announces nothing.</param>
public sealed class TaskJournalledKind(ITaskRepository tasks, IServiceScopeFactory? scopes = null) : SqliteJournalledKind
{
    /// <summary>What <c>revisions.document_kind</c> calls a task.</summary>
    internal const string TaskKind = "task";

    private readonly ITaskRepository _tasks = tasks ?? throw new ArgumentNullException(nameof(tasks));

    public override IReadOnlyCollection<string> Kinds { get; } = [TaskKind];

    /// <summary>Coalesced to its <c>created_at</c>, as the store reads it.</summary>
    public override async Task<string?> HeldStampAsync(SqliteConnection connection, string id, CancellationToken cancellationToken)
    {
        if (!await TableExistsAsync(connection, "tasks", cancellationToken).ConfigureAwait(false)) return null;

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COALESCE(updated_at, created_at) FROM tasks WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
    }

    public override async Task<ChangedDocument> DescribeAsync(
        SqliteConnection connection,
        DocumentKey key,
        string? before,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);

        var current = await CurrentAsync(connection, key.Id, cancellationToken).ConfigureAwait(false);
        var previous = before is null
            ? null
            : await SqliteTaskRepository.ReadBeforeImageAsync(connection, before, cancellationToken).ConfigureAwait(false);

        var beforeText = before is null ? null
            : previous is not null ? TaskEntryText.Of(previous)
            : SqliteChangeJournal.Fields(before);

        return new ChangedDocument(
            TaskKind,
            key.Id,
            current?.Title ?? previous?.Title ?? SqliteChangeJournal.TitleOf(before) ?? key.Id,
            beforeText,
            current is null ? null : TaskEntryText.Of(current));
    }

    public override async Task<RestoreStep> PlanAsync(
        SqliteConnection connection,
        DocumentKey key,
        string? before,
        bool conflict,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);

        var current = await CurrentAsync(connection, key.Id, cancellationToken).ConfigureAwait(false);
        var prior = before is null
            ? null
            : await SqliteTaskRepository.ReadBeforeImageAsync(connection, before, cancellationToken).ConfigureAwait(false);

        var action = before is null ? RestoreAction.Tombstone
            : prior is not null ? RestoreAction.Revert
            : RestoreAction.Unsupported;

        return new RestoreStep(key, current?.Title ?? prior?.Title ?? key.Id, action, conflict);
    }

    /// <summary>A stale save is a conflict, kept; any other exception the save throws
    /// reaches the caller, which counts it failed.</summary>
    public override Task<bool> RestoreAsync(SqliteRestoreRequest request, CancellationToken cancellationToken) =>
        scopes is null
            ? WriteBackAsync(request, cancellationToken)
            : WriteOutsideCommand.RunAsync(scopes, () => WriteBackAsync(request, cancellationToken));

    private async Task<bool> WriteBackAsync(SqliteRestoreRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        await using var connection = await SqliteTaskRepository
            .OpenForJournalAsync(request.DatabasePath, cancellationToken).ConfigureAwait(false);
        var current = await SqliteTaskRepository.ReadCurrentAsync(connection, request.Key.Id, cancellationToken).ConfigureAwait(false);

        try
        {
            if (request.Before is null)
            {
                // Created by the change set: tombstoned, so the deletion travels. One
                // already gone or already a tombstone has nothing left to take back.
                if (current is null || current.DeletedAt is not null) return false;

                current.MarkDeleted();
                await _tasks.SaveAsync(current, cancellationToken).ConfigureAwait(false);
                return true;
            }

            if (await SqliteTaskRepository.ReadBeforeImageAsync(connection, request.Before, cancellationToken).ConfigureAwait(false) is not { } prior)
            {
                return false;
            }

            // Saved against the version held now, and stamped past it; a row gone
            // altogether is written back as it was, stamped now.
            prior.Supersede(current?.UpdatedAt ?? prior.UpdatedAt, current is null ? prior.DeletedAt : current.DeletedAt);
            await _tasks.SaveAsync(prior, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (StaleTaskWriteException)
        {
            // Somebody saved the task between the check and this write: a conflict, kept.
            return false;
        }
    }

    /// <summary>The task as stored now, or null — on a file no task was written to too.</summary>
    private static async Task<Tasks.Domain.TaskItem?> CurrentAsync(SqliteConnection connection, string id, CancellationToken cancellationToken) =>
        await TableExistsAsync(connection, "tasks", cancellationToken).ConfigureAwait(false)
            ? await SqliteTaskRepository.ReadCurrentAsync(connection, id, cancellationToken).ConfigureAwait(false)
            : null;
}
