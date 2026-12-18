namespace Backlog.Modules.Devbook.Abstractions;

/// <summary>
/// Where Backlog keeps which way each devbook sync unit is levelled — the
/// direction map per repository. Keyed by repository alias
/// (<see cref="DevbookSubject.AliasKey"/>) and a block's folder-qualified address —
/// <c>domain/inbox/context.md</c>, <c>domain/work/domain.task.md#task</c> — so a clone's
/// layout never splits one block in two. It keeps only what is stated; resolving is
/// <c>DevbookSync.ResolveUnit</c>'s. Refusing an archived repository is the caller's.
/// </summary>
/// <remarks>Term: .devbook/domain/devbook/domain.md#sync-unit</remarks>
public interface IDevbookSyncDirectionStore
{
    /// <summary>Raised after any write, on whichever thread wrote.</summary>
    event Action? Changed;

    /// <summary>Every direction stated for one repository, by address.</summary>
    IReadOnlyList<DevbookSyncStatement> List(string? repositoryAlias);

    /// <summary>The direction stated at one address, or null when none is —
    /// the block inherits.</summary>
    string? Get(string? repositoryAlias, string address);

    /// <summary>
    /// States a direction at an address, or clears it with a null or blank
    /// <paramref name="direction"/> so the block inherits. Answers the statement
    /// kept, or null when cleared.
    /// </summary>
    /// <param name="by">Who is setting it — the host's author, never a
    /// caller's.</param>
    /// <exception cref="ArgumentException">The direction is none of
    /// <c>DevbookSync.Directions</c>, or the address names no devbook
    /// folder.</exception>
    DevbookSyncStatement? Set(string? repositoryAlias, string address, string? direction, string by);

    /// <summary>Whether the repository's Markdown statements have been copied in
    /// already.</summary>
    bool IsImported(string? repositoryAlias);

    /// <summary>
    /// Copies the directions a repository's Markdown states into its map, once:
    /// only addresses the map does not hold yet, then the repository is marked
    /// imported. A no-op on a repository already marked, so a person's choice is
    /// never overwritten by what a chapter still says.
    /// </summary>
    void Import(string? repositoryAlias, IEnumerable<(string Address, string Direction)> stated);
}

/// <summary>One stated direction: the block's address, the direction, and who
/// set it when.</summary>
public sealed record DevbookSyncStatement(string Address, string Direction, string By, DateTimeOffset At)
{
    /// <summary>The author of a statement <see cref="IDevbookSyncDirectionStore.Import"/>
    /// copied in: the chapter stated it, no person here did.</summary>
    public const string ImportedBy = "markdown";
}
