namespace Backlog.Modules.Factory.Shipping;

/// <summary>Where the Factory keeps its ship watches, one per run.</summary>
public interface IShipWatchStore
{
    /// <summary>The watch over <paramref name="runId"/>'s pull request, or null.</summary>
    ShipWatch? Find(string runId);

    /// <summary>Every watch kept.</summary>
    IReadOnlyList<ShipWatch> List();

    /// <summary>Writes the watch whole.</summary>
    void Save(ShipWatch watch);
}

/// <summary>
/// A pull request as the ship flow reads it, from the state Backlog already reads (local ADR
/// 0042): no title, body or branch name.
/// </summary>
/// <param name="Url">Its address.</param>
/// <param name="IsOpen">Neither merged nor closed.</param>
/// <param name="IsMerged">Merged.</param>
/// <param name="Head">The head commit, or null where the read did not carry it.</param>
/// <param name="ChecksFailing">A check on the head failed.</param>
/// <param name="ChecksGreen">Every check on the head passed, and at least one ran.</param>
/// <param name="Behind">The base moved on and the repository requires the head up to date.</param>
/// <param name="Conflicts">GitHub cannot merge it until conflicts with the base are resolved.</param>
public sealed record ShipPullRequest(
    string Url,
    bool IsOpen,
    bool IsMerged,
    string? Head,
    bool ChecksFailing,
    bool ChecksGreen,
    bool Behind,
    bool Conflicts);

/// <summary>The pull request facts the ship flow watches, read through Repositories' contract.</summary>
public interface IShipPullRequests
{
    /// <summary>The pull request, or null when it could not be read.</summary>
    Task<ShipPullRequest?> ReadAsync(string repository, int number, CancellationToken cancellationToken = default);

    /// <summary>When someone the repository trusts last said something on it after
    /// <paramref name="after"/>, or null.</summary>
    Task<DateTimeOffset?> LatestTrustedCommentAsync(string repository, int number, DateTimeOffset after, CancellationToken cancellationToken = default);
}

/// <summary>One ship request to queue: the run's entry and repository, and the block, pull
/// request and head its brief names.</summary>
public sealed record ShipRequest(string Repository, Guid EntryId, string Block, int PullRequest, string Head);

/// <summary>The session request queue, as the ship flow uses it (local ADR 0038 §1, as amended).</summary>
public interface IShipSessionQueue
{
    /// <summary>
    /// Queues one ship request with its fixed brief. Answers null once queued, or why it was
    /// not: the app queues one only for a run that a session request started, in that
    /// request's clone folder.
    /// </summary>
    Task<string?> QueueAsync(ShipRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Why a ship flow stopped, for the notice that asks the person.</summary>
public sealed record ShipStop(string RunId, string Repository, int PullRequest, string? Url, Guid? EntryId, string Reason);

/// <summary>Tells the person a ship flow stopped (local ADR 0079 §6): a limit is spent, a block
/// could not go on, or the change now comes to them.</summary>
public interface IShipNotices
{
    /// <summary>Raises the notice. Never throws for the notice's sake.</summary>
    Task StoppedAsync(ShipStop stop, CancellationToken cancellationToken = default);
}

/// <summary>No notices: a host without notifications.</summary>
public sealed class NoShipNotices : IShipNotices
{
    /// <inheritdoc />
    public Task StoppedAsync(ShipStop stop, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
