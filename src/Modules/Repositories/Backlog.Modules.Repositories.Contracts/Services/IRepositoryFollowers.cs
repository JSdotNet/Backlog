namespace Backlog.Modules.Repositories.Contracts.Services;

/// <summary>
/// What the other contexts file under a repository, as Repositories' pages ask after it: the
/// tasks and inbox items that follow a rename, the open tasks counted before an archive, and
/// their move or drop. Answered by the host, which sends the followers' own commands; a host
/// that composes no follower answers nought and offers no refile.
/// </summary>
/// <remarks>Decision: local ADR 0085 §5</remarks>
public interface IRepositoryFollowers
{
    /// <summary>Whether open tasks can be moved or dropped here: false in a host that composes
    /// no Work module.</summary>
    bool CanRefile { get; }

    /// <summary>How many open tasks (Draft, Ready, In progress) name the repository
    /// <paramref name="repositoryId"/> (<c>owner/name</c>); nought where no Work module is
    /// composed.</summary>
    Task<int> CountOpenTasksAsync(string repositoryId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves the open tasks filed under <paramref name="repositoryId"/> to
    /// <paramref name="moveTo"/>, or drops them when <paramref name="drop"/> is set (then
    /// <paramref name="moveTo"/> is null). Answers how many changed, or Work's refusal.
    /// </summary>
    Task<Result<int>> RefileOpenTasksAsync(string repositoryId, string? moveTo, bool drop, CancellationToken cancellationToken = default);

    /// <summary>Re-points the tasks and the inbox items that named the repository by
    /// <paramref name="oldId"/> to <paramref name="newId"/>. Each follower answers on its own,
    /// so one refusing does not undo the other.</summary>
    Task<RepositoryRenameFollowed> FollowRenameAsync(string oldId, string newId, CancellationToken cancellationToken = default);
}

/// <summary>How each follower took a rename: the number of tasks and of inbox items
/// re-pointed, or that follower's refusal. A follower the host does not compose answers
/// nought.</summary>
public sealed record RepositoryRenameFollowed(Result<int> Tasks, Result<int> InboxItems);
