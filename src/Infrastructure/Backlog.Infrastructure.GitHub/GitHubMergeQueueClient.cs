using System.Text.Json;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// What the merge queue asks GitHub beyond a pull request's own state (local ADR 0094 §27): the
/// checks on a branch's newest commit, and a pull request that reverts a merged one.
/// </summary>
public interface IGitHubMergeQueueClient
{
    /// <summary>
    /// The newest commit on <paramref name="branch"/> and its combined check state —
    /// <c>SUCCESS</c>, <c>FAILURE</c>, <c>ERROR</c>, <c>PENDING</c> or <c>EXPECTED</c> — or a
    /// null state when the commit has no checks at all.
    /// </summary>
    /// <exception cref="GitHubException">The branch could not be read.</exception>
    Task<GitHubBranchCheckRollup> ReadBranchChecksAsync(GitHubRepositoryRef repository, string branch, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a pull request reverting merged pull request <paramref name="number"/>, through
    /// GitHub's own <c>revertPullRequest</c>, and answers the new one's number and address.
    /// </summary>
    /// <exception cref="GitHubException">GitHub refused: the pull request is not merged, the
    /// revert conflicts, or the account may not write.</exception>
    Task<GitHubOpenedRevert> RevertPullRequestAsync(GitHubRepositoryRef repository, int number, string body, CancellationToken cancellationToken = default);
}

/// <summary>A branch's newest commit and its combined check state, or a null state for
/// none.</summary>
public sealed record GitHubBranchCheckRollup(string? Head, string? State);

/// <summary>The revert pull request GitHub opened.</summary>
public sealed record GitHubOpenedRevert(int Number, string Url);

/// <inheritdoc />
public sealed class GitHubMergeQueueClient(IGitHubTransport transport) : IGitHubMergeQueueClient
{
    private const string BranchChecksQuery = """
        query($owner: String!, $name: String!, $ref: String!) {
          repository(owner: $owner, name: $name) {
            ref(qualifiedName: $ref) {
              target { ... on Commit { oid statusCheckRollup { state } } }
            }
          }
        }
        """;

    private const string PullRequestIdQuery = """
        query($owner: String!, $name: String!, $number: Int!) {
          repository(owner: $owner, name: $name) {
            pullRequest(number: $number) { id title }
          }
        }
        """;

    private const string RevertMutation = """
        mutation($id: ID!, $title: String!, $body: String!) {
          revertPullRequest(input: { pullRequestId: $id, title: $title, body: $body }) {
            revertPullRequest { number url }
          }
        }
        """;

    private readonly IGitHubTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    /// <inheritdoc />
    public async Task<GitHubBranchCheckRollup> ReadBranchChecksAsync(GitHubRepositoryRef repository, string branch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);

        var data = await GitHubGraphQl.SendAsync(
            _transport,
            repository,
            BranchChecksQuery,
            new Dictionary<string, object?>
            {
                ["owner"] = repository.Owner,
                ["name"] = repository.Name,
                ["ref"] = "refs/heads/" + branch.Trim(),
            },
            cancellationToken).ConfigureAwait(false);

        return ReadBranchChecks(data);
    }

    /// <inheritdoc />
    public async Task<GitHubOpenedRevert> RevertPullRequestAsync(GitHubRepositoryRef repository, int number, string body, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);

        var pull = await GitHubGraphQl.SendAsync(
            _transport,
            repository,
            PullRequestIdQuery,
            new Dictionary<string, object?>
            {
                ["owner"] = repository.Owner,
                ["name"] = repository.Name,
                ["number"] = number,
            },
            cancellationToken).ConfigureAwait(false);

        if (Path(pull, "repository", "pullRequest") is not { } found
            || String(found, "id") is not { Length: > 0 } id)
        {
            throw new GitHubException($"GitHub has no pull request {repository.FullName}#{number} to revert.");
        }

        var title = $"Revert \"{String(found, "title") ?? $"#{number}"}\"";

        var data = await GitHubGraphQl.SendAsync(
            _transport,
            repository,
            RevertMutation,
            new Dictionary<string, object?>
            {
                ["id"] = id,
                ["title"] = title.Length > 250 ? title[..250] : title,
                ["body"] = body ?? string.Empty,
            },
            cancellationToken).ConfigureAwait(false);

        return ReadOpenedRevert(data)
            ?? throw new GitHubException($"GitHub opened no revert of {repository.FullName}#{number}.");
    }

    /// <summary>The head commit and its rollup state from a branch read; a missing branch or
    /// commit reads as no head and no state.</summary>
    internal static GitHubBranchCheckRollup ReadBranchChecks(JsonElement data)
    {
        if (Path(data, "repository", "ref", "target") is not { } commit) return new GitHubBranchCheckRollup(null, null);

        var state = Path(commit, "statusCheckRollup") is { } rollup ? String(rollup, "state") : null;
        return new GitHubBranchCheckRollup(String(commit, "oid"), state);
    }

    /// <summary>The revert pull request from the mutation's answer, or null.</summary>
    internal static GitHubOpenedRevert? ReadOpenedRevert(JsonElement data)
    {
        if (Path(data, "revertPullRequest", "revertPullRequest") is not { } opened) return null;

        return opened.TryGetProperty("number", out var number)
            && number.ValueKind == JsonValueKind.Number
            && number.TryGetInt32(out var value)
            && String(opened, "url") is { Length: > 0 } url
                ? new GitHubOpenedRevert(value, url)
                : null;
    }

    private static JsonElement? Path(JsonElement element, params string[] names)
    {
        var current = element;
        foreach (var name in names)
        {
            if (current.ValueKind != JsonValueKind.Object
                || !current.TryGetProperty(name, out var next)
                || next.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            current = next;
        }

        return current;
    }

    private static string? String(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object
        && item.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
