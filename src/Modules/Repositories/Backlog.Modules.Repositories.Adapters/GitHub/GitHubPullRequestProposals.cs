using System.Text;
using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;

namespace Backlog.Modules.Repositories.Adapters.GitHub;

/// <summary>
/// <see cref="IPullRequestProposals"/> over GitHub's REST API: the file written as UTF-8 on the
/// proposal's branch, and the pull request opened into the default branch. An unregistered or
/// archived repository, and anything GitHub refuses, answers a failed result in words a person
/// reads; nothing throws for GitHub's sake.
/// </summary>
public sealed class GitHubPullRequestProposals(Func<string, GitHubRepositoryRef?> findRepository, IGitHubPullRequestProposalClient client) : IPullRequestProposals
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Func<string, GitHubRepositoryRef?> _findRepository = findRepository ?? throw new ArgumentNullException(nameof(findRepository));
    private readonly IGitHubPullRequestProposalClient _client = client ?? throw new ArgumentNullException(nameof(client));

    /// <inheritdoc />
    public async Task<Result<PullRequestReference>> OpenAsync(FileChangeProposal proposal, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);

        if (Refusal(proposal.Repository) is { } refused) return Result.Failure<PullRequestReference>(refused);
        var found = _findRepository(proposal.Repository)!;

        try
        {
            var opened = await _client.OpenAsync(
                found,
                proposal.Branch,
                proposal.Path,
                Utf8.GetBytes(proposal.Content ?? string.Empty),
                proposal.CommitMessage,
                proposal.Title,
                proposal.Body,
                proposal.Draft,
                cancellationToken).ConfigureAwait(false);

            return Result.Success(new PullRequestReference(found.FullName, opened.Number));
        }
        catch (Exception exception) when (exception is GitHubException or GitHubNotConfiguredException or HttpRequestException)
        {
            return Result.Failure<PullRequestReference>(PullRequestErrors.Refused(exception.Message));
        }
    }

    /// <inheritdoc />
    public async Task<Result<string>> CommitAsync(
        string repository,
        string branch,
        string path,
        string content,
        string commitMessage,
        CancellationToken cancellationToken = default)
    {
        if (Refusal(repository) is { } refused) return Result.Failure<string>(refused);
        var found = _findRepository(repository)!;

        try
        {
            var head = await _client.CommitAsync(
                found,
                branch,
                path,
                Utf8.GetBytes(content ?? string.Empty),
                commitMessage,
                cancellationToken).ConfigureAwait(false);

            return Result.Success(head);
        }
        catch (Exception exception) when (exception is GitHubException or GitHubNotConfiguredException or HttpRequestException)
        {
            return Result.Failure<string>(PullRequestErrors.Refused(exception.Message));
        }
    }

    /// <summary>Why nothing is sent for <paramref name="repository"/>: it is not registered, or
    /// it is archived (local ADR 0029); null when it may be written to.</summary>
    private Error? Refusal(string repository) => _findRepository(repository) switch
    {
        null => PullRequestErrors.Refused($"{repository} is not a registered repository, so Backlog cannot propose a change to it."),
        { Archived: true } archived => PullRequestErrors.Refused($"{archived.FullName} is archived, so Backlog does not propose changes to it. Unarchive it in Settings first."),
        _ => null,
    };
}
