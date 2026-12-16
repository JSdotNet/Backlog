using System.Text.Json;

namespace Backlog.Infrastructure.GitHub;

/// <summary>
/// Proposes a change to one file as a pull request (local ADR 0081 as amended): the file is
/// written on its own branch, cut from the default branch's head, and a pull request opens into
/// the default branch. The default branch itself is never written. Kept off
/// <see cref="IGitHubClient"/> so the fakes that implement it are not widened.
/// </summary>
public interface IGitHubPullRequestProposalClient
{
    /// <summary>
    /// Writes <paramref name="content"/> to <paramref name="path"/> on <paramref name="branch"/>
    /// — cut from the default branch's head when it is not there yet, written on as it stands
    /// when it is — and opens a pull request from it into the default branch.
    /// </summary>
    /// <exception cref="GitHubException">GitHub refused a step, <paramref name="branch"/> is the
    /// default branch, or a pull request from the branch is already open.</exception>
    Task<GitHubPullRequestRef> OpenAsync(
        GitHubRepositoryRef repository,
        string branch,
        string path,
        byte[] content,
        string commitMessage,
        string title,
        string body,
        bool draft,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes <paramref name="content"/> to <paramref name="path"/> on the existing
    /// <paramref name="branch"/>, and answers the branch's head commit afterwards. Bytes the
    /// branch already holds make no commit, and answer the head as it stands.
    /// </summary>
    /// <exception cref="GitHubException">GitHub refused, or the branch is not there.</exception>
    Task<string> CommitAsync(
        GitHubRepositoryRef repository,
        string branch,
        string path,
        byte[] content,
        string commitMessage,
        CancellationToken cancellationToken = default);
}

/// <summary>The pull request a proposal opened: its number and its address.</summary>
public sealed record GitHubPullRequestRef(int Number, string Url);

/// <inheritdoc />
public sealed class GitHubPullRequestProposalClient(IGitHubTransport transport) : IGitHubPullRequestProposalClient
{
    private readonly IGitHubTransport _transport = transport ?? throw new ArgumentNullException(nameof(transport));

    /// <inheritdoc />
    public async Task<GitHubPullRequestRef> OpenAsync(
        GitHubRepositoryRef repository,
        string branch,
        string path,
        byte[] content,
        string commitMessage,
        string title,
        string body,
        bool draft,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        branch = branch.Trim();
        var defaultBranch = await DefaultBranchAsync(repository, cancellationToken).ConfigureAwait(false);
        if (string.Equals(branch, defaultBranch, StringComparison.OrdinalIgnoreCase))
        {
            throw new GitHubException($"Backlog proposes a change on its own branch, never on {repository.FullName}'s default branch {defaultBranch}.");
        }

        if (!await BranchExistsAsync(repository, branch, cancellationToken).ConfigureAwait(false))
        {
            var head = await HeadAsync(repository, defaultBranch, cancellationToken).ConfigureAwait(false)
                ?? throw new GitHubException($"GitHub did not return the head of {repository.FullName}'s {defaultBranch} to branch from.");

            await _transport.SendAsync(
                HttpMethod.Post,
                $"{Repo(repository)}/git/refs",
                new Dictionary<string, object?> { ["ref"] = $"refs/heads/{branch}", ["sha"] = head },
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        await WriteAsync(repository, branch, path, content, commitMessage, cancellationToken).ConfigureAwait(false);

        var opened = await _transport.SendAsync(
            HttpMethod.Post,
            $"{Repo(repository)}/pulls",
            new Dictionary<string, object?>
            {
                ["title"] = title,
                ["head"] = branch,
                ["base"] = defaultBranch,
                ["body"] = body ?? string.Empty,
                ["draft"] = draft,
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);

        return ReadOpened(opened)
            ?? throw new GitHubException($"GitHub opened no pull request from {branch} in {repository.FullName}.");
    }

    /// <inheritdoc />
    public async Task<string> CommitAsync(
        GitHubRepositoryRef repository,
        string branch,
        string path,
        byte[] content,
        string commitMessage,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentException.ThrowIfNullOrWhiteSpace(branch);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);

        branch = branch.Trim();
        var commit = await WriteAsync(repository, branch, path, content, commitMessage, cancellationToken).ConfigureAwait(false);
        if (commit is not null) return commit;

        return await HeadAsync(repository, branch, cancellationToken).ConfigureAwait(false)
            ?? throw new GitHubException($"GitHub did not return the head of {branch} in {repository.FullName}.");
    }

    /// <summary>The file's path in the Contents API, escaped segment by segment so a path
    /// with folders in it stays one: escaping it whole would send the slashes as <c>%2F</c>,
    /// which names one file with a slash in its name.</summary>
    internal static string ContentsPath(GitHubRepositoryRef repository, string path) =>
        $"{Repo(repository)}/contents/" + Segments(path);

    /// <summary>The pull request from GitHub's answer to <c>POST pulls</c>, or null.</summary>
    internal static GitHubPullRequestRef? ReadOpened(JsonElement opened) =>
        opened.ValueKind == JsonValueKind.Object
        && opened.TryGetProperty("number", out var number)
        && number.ValueKind == JsonValueKind.Number
        && number.TryGetInt32(out var value)
        && String(opened, "html_url") is { Length: > 0 } url
            ? new GitHubPullRequestRef(value, url)
            : null;

    /// <summary>
    /// Writes the file on the branch, naming the blob it replaces, and answers the new commit;
    /// null when the branch already holds these bytes, so nothing was committed.
    /// </summary>
    private async Task<string?> WriteAsync(
        GitHubRepositoryRef repository,
        string branch,
        string path,
        byte[] content,
        string commitMessage,
        CancellationToken cancellationToken)
    {
        var resource = ContentsPath(repository, path);

        string? existingSha = null;
        try
        {
            var existing = await _transport.SendAsync(
                HttpMethod.Get,
                $"{resource}?ref={Uri.EscapeDataString(branch)}",
                body: null,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            existingSha = existing.ValueKind == JsonValueKind.Object ? String(existing, "sha") : null;
        }
        catch (GitHubException exception) when (exception.IsNotFound)
        {
            // Not on the branch yet: the write below creates it. A branch that is not there
            // answers the same, and the write is refused for it in GitHub's words.
        }

        if (string.Equals(existingSha, GitHubClient.GitBlobSha(content), StringComparison.OrdinalIgnoreCase)) return null;

        var payload = new Dictionary<string, object?>
        {
            ["message"] = commitMessage,
            ["content"] = Convert.ToBase64String(content),
            ["branch"] = branch,
        };
        if (existingSha is not null) payload["sha"] = existingSha;

        JsonElement written;
        try
        {
            written = await _transport.SendAsync(HttpMethod.Put, resource, payload, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (GitHubException exception) when (exception.IsNotFound)
        {
            throw new GitHubException(
                $"GitHub could not write {path} on {branch} in {repository.FullName}: the branch or the repository is not there, or the signed-in account cannot write to it.",
                exception)
            {
                Status = exception.Status,
            };
        }

        return written.ValueKind == JsonValueKind.Object
            && written.TryGetProperty("commit", out var commit)
            && commit.ValueKind == JsonValueKind.Object
                ? String(commit, "sha")
                : null;
    }

    private async Task<string> DefaultBranchAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken)
    {
        var details = await _transport.SendAsync(HttpMethod.Get, Repo(repository), body: null, cancellationToken: cancellationToken).ConfigureAwait(false);

        return String(details, "default_branch") is { Length: > 0 } name
            ? name
            : throw new GitHubException($"GitHub did not name {repository.FullName}'s default branch to propose into.");
    }

    private async Task<bool> BranchExistsAsync(GitHubRepositoryRef repository, string branch, CancellationToken cancellationToken)
    {
        try
        {
            await _transport.SendAsync(HttpMethod.Get, RefPath(repository, branch), body: null, cancellationToken: cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (GitHubException exception) when (exception.IsNotFound)
        {
            return false;
        }
    }

    private async Task<string?> HeadAsync(GitHubRepositoryRef repository, string branch, CancellationToken cancellationToken)
    {
        var found = await _transport.SendAsync(HttpMethod.Get, RefPath(repository, branch), body: null, cancellationToken: cancellationToken).ConfigureAwait(false);

        return found.ValueKind == JsonValueKind.Object
            && found.TryGetProperty("object", out var target)
            && target.ValueKind == JsonValueKind.Object
                ? String(target, "sha")
                : null;
    }

    private static string Repo(GitHubRepositoryRef repository) => $"repos/{repository.Owner}/{repository.Name}";

    /// <summary>A branch's ref, its name escaped segment by segment: <c>factory/backlog</c>
    /// is the ref <c>heads/factory/backlog</c>, not one segment with a slash in it.</summary>
    private static string RefPath(GitHubRepositoryRef repository, string branch) =>
        $"{Repo(repository)}/git/ref/heads/{Segments(branch)}";

    private static string Segments(string path) =>
        string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Uri.EscapeDataString));

    private static string? String(JsonElement item, string name) =>
        item.ValueKind == JsonValueKind.Object
        && item.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
