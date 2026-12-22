namespace Backlog.Modules.Repositories.Contracts.Services;

/// <summary>One registered repository as the pull requests pane reads it: its name, the alias
/// it goes by here, and the labels its pull requests are filtered by — empty for none.</summary>
public sealed record PullRequestRepository(string FullName, string Alias, IReadOnlyList<string> PullRequestLabels);

/// <summary>
/// The repository registry as the pull requests pane reads it (local ADR 0102 §2, local ADR 0085
/// §5): every registered repository, archived ones included, with its alias and label filter, read
/// fresh at each ask. Repositories answers it over the GitHub settings file.
/// </summary>
public interface IPullRequestRepositories
{
    /// <summary>Every registered repository, in the registry's order.</summary>
    IReadOnlyList<PullRequestRepository> Registered { get; }

    /// <summary>Raised after the registry, or anything else in the GitHub settings file, changed.</summary>
    event Action? Changed;
}

/// <summary>The windows the pull request readers read over.</summary>
public static class PullRequestWindows
{
    /// <summary>How far back the merged view reads: the GitHub client's own window, which a
    /// Repositories test holds equal to this one.</summary>
    public static TimeSpan RecentlyMerged { get; } = TimeSpan.FromDays(14);

    /// <summary>How many merged pull requests of one repository the merged view reads at most,
    /// the most recently updated first: the GitHub client's page size times its page cap, which
    /// the same test holds equal to this.</summary>
    public const int MergedReadCap = 500;
}
