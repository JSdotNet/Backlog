using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Contracts.Services;

namespace Backlog.Modules.Repositories.GitHub;

/// <summary>Repositories' <see cref="IIssueFiling"/> over the GitHub client: the repository is the
/// registered one when it is registered, so its account binding is used, else github.com's as this
/// machine is signed in (local ADR 0085 §5).</summary>
public sealed class GitHubIssueFiling(GitHubIntegration gitHub) : IIssueFiling
{
    private readonly GitHubIntegration _gitHub = gitHub ?? throw new ArgumentNullException(nameof(gitHub));

    public async Task<string> UploadFileAsync(
        string owner,
        string name,
        string path,
        string branch,
        byte[] content,
        string commitMessage,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var uploaded = await _gitHub.UploadFileAsync(_gitHub.RepositoryFor(owner, name), path, branch, content, commitMessage, cancellationToken);
            return uploaded.DownloadUrl;
        }
        catch (GitHubException ex)
        {
            throw new IssueFilingException(ex.Message, ex);
        }
    }

    public async Task<FiledIssue> CreateIssueAsync(
        string owner,
        string name,
        string title,
        string body,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var issue = await _gitHub.CreateIssueAsync(_gitHub.RepositoryFor(owner, name), title, body, cancellationToken: cancellationToken);
            return new FiledIssue(issue.RepoFullName, issue.IssueNumber);
        }
        catch (GitHubException ex)
        {
            throw new IssueFilingException(ex.Message, ex);
        }
    }
}
