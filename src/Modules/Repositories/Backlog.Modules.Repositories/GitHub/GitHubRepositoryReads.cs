using Backlog.Infrastructure.GitHub;

namespace Backlog.Modules.Repositories.GitHub;

/// <summary>
/// <see cref="IRepositoryReads"/> over the settings store the repository registry is kept in: it
/// copies four fields out of each row, so a token or an account never reaches the caller.
/// </summary>
/// <param name="settings">The repository registry.</param>
internal sealed class GitHubRepositoryReads(GitHubSettingsStore settings) : IRepositoryReads
{
    public IReadOnlyList<ListRepositories.Repository> ListRepositories() =>
        [.. settings.Current.Repositories.Select(Row)];

    private static ListRepositories.Repository Row(GitHubRepositoryRef repository) =>
        new(
            repository.FullName,
            repository.Alias,
            string.IsNullOrWhiteSpace(repository.CloneDirectory) ? null : repository.CloneDirectory,
            repository.Archived);
}
