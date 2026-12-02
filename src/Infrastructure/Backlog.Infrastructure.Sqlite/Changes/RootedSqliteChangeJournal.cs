using Backlog.SharedKernel.Changes;

namespace Backlog.Infrastructure.Sqlite.Changes;

/// <summary>
/// An <see cref="IChangeJournal"/> that follows a folder somebody can move, the way the
/// stores beside it do: the root is read per call, so the journal read is always the one
/// beside the documents the app is writing. The kinds are asked per call too, so the order
/// the hosts register them in does not matter.
/// </summary>
public sealed class RootedSqliteChangeJournal(
    Func<string> currentRootDirectory,
    Func<IEnumerable<SqliteJournalledKind>>? kinds = null) : IChangeJournal
{
    private readonly Func<string> _currentRootDirectory =
        currentRootDirectory ?? throw new ArgumentNullException(nameof(currentRootDirectory));

    public Task<IReadOnlyList<ChangeSetEntry>> ListAsync(
        string? sessionId = null,
        int limit = 200,
        CancellationToken cancellationToken = default) =>
        Current.ListAsync(sessionId, limit, cancellationToken);

    public Task<IReadOnlyList<ChangeSetEntry>> QueryAsync(ChangeSetQuery query, CancellationToken cancellationToken = default) =>
        Current.QueryAsync(query, cancellationToken);

    public Task<ChangeSetEntry?> FindAsync(Guid changeSetId, CancellationToken cancellationToken = default) =>
        Current.FindAsync(changeSetId, cancellationToken);

    public Task<IReadOnlyList<ChangedDocument>> ReadAsync(Guid changeSetId, CancellationToken cancellationToken = default) =>
        Current.ReadAsync(changeSetId, cancellationToken);

    private SqliteChangeJournal Current =>
        new(SqliteDatabaseFile.PathFor(_currentRootDirectory()), kinds?.Invoke());
}
