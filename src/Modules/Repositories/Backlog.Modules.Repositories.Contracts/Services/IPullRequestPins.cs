using Backlog.Modules.Repositories.Contracts.DataTransferObjects;

namespace Backlog.Modules.Repositories.Contracts.Services;

/// <summary>
/// The pull requests the person pinned on the pull requests pane (local ADR 0102): listed whatever
/// the filters say, and after they merge or close, until unpinned. Kept per user; Repositories
/// answers it over the pins file (local ADR 0085 §5), so the pane reads and writes no file itself.
/// </summary>
public interface IPullRequestPins
{
    /// <summary>The pinned pull requests, in the order they were pinned.</summary>
    IReadOnlyList<PullRequestReference> Pins { get; }

    /// <summary>Raised after a pin was added or removed.</summary>
    event Action? Changed;

    /// <summary>Whether the pull request is pinned.</summary>
    bool IsPinned(string repositoryFullName, int number);

    /// <summary>Pins the pull request; pinning one already pinned changes nothing.</summary>
    void Pin(string repositoryFullName, int number);

    /// <summary>Unpins the pull request; unpinning one not pinned changes nothing.</summary>
    void Unpin(string repositoryFullName, int number);
}
