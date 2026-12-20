using System.ComponentModel;

using Backlog.Infrastructure.GitHub;

using ModelContextProtocol.Server;

namespace Backlog.Modules.Repositories.Adapters.Mcp;

/// <summary>
/// Backlog's repositories for the herdr New session view (local ADR 0093 §11):
/// <c>list_repositories</c> answers each configured repository's owner/name, alias, local clone
/// folder and archived flag, in the registry's order. It reads the settings store the
/// repository registry is kept in and copies four fields out of each row, so a token or an
/// account never reaches the grant that reads it.
/// </summary>
/// <param name="settings">The repository registry.</param>
[McpServerToolType]
public sealed class RepositoryTools(GitHubSettingsStore settings)
{
    internal const string ListRepositoriesName = "list_repositories";

    [McpServerTool(Name = ListRepositoriesName, Title = "List Backlog's repositories", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description(
        "The repositories configured in Backlog, in the order Settings lists them: each one's owner/name, its alias, "
        + "the local clone folder (null when none is set) and whether it is archived. Read-only.")]
    public RepositoriesPayload ListRepositories() =>
        new([.. settings.Current.Repositories.Select(RepositoryPayload.From)]);
}

/// <summary>The answer of <c>list_repositories</c>.</summary>
/// <param name="Repositories">Every configured repository, in the registry's order.</param>
public sealed record RepositoriesPayload(IReadOnlyList<RepositoryPayload> Repositories);

/// <summary>One configured repository, as <c>list_repositories</c> answers it: these four fields
/// and nothing else.</summary>
/// <param name="FullName">The repository as owner/name.</param>
/// <param name="Alias">The short name Backlog shows it under.</param>
/// <param name="CloneDirectory">The local clone folder, or null when none is set.</param>
/// <param name="Archived">Whether the repository is archived in Backlog.</param>
public sealed record RepositoryPayload(string FullName, string Alias, string? CloneDirectory, bool Archived)
{
    internal static RepositoryPayload From(GitHubRepositoryRef repository) =>
        new(
            repository.FullName,
            repository.Alias,
            string.IsNullOrWhiteSpace(repository.CloneDirectory) ? null : repository.CloneDirectory,
            repository.Archived);
}
