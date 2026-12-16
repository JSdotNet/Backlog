using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Repositories.Abstractions.Services;

/// <summary>
/// A change to one file, proposed as a pull request from its own branch into the default
/// branch.
/// </summary>
/// <param name="Repository">The repository, by <c>owner/name</c>.</param>
/// <param name="Branch">The branch the file is written on; never the default branch. Cut from
/// the default branch's head when it is not there yet.</param>
/// <param name="Path">The repository-relative path, <c>/</c>-separated.</param>
/// <param name="Content">The file's whole text.</param>
/// <param name="CommitMessage">The message of the commit that writes it.</param>
/// <param name="Title">The pull request's title.</param>
/// <param name="Body">The pull request's description.</param>
/// <param name="Draft">Whether the pull request opens as a draft.</param>
public sealed record FileChangeProposal(
    string Repository,
    string Branch,
    string Path,
    string Content,
    string CommitMessage,
    string Title,
    string Body,
    bool Draft = false);

/// <summary>
/// Opens the pull request that proposes a change to one file, and adds later changes to it as
/// commits on its branch. Repository Management owns it because it owns pull request state
/// (local ADR 0042); the Factory proposes its <c>.devbook/factory.json</c> through it (local ADR
/// 0081 as amended). Nothing is ever written to the default branch, and nothing throws for
/// GitHub's sake: a refusal is a failed result worded for a person.
/// </summary>
public interface IPullRequestProposals
{
    /// <summary>Writes the file on the proposal's branch and opens a pull request from it into
    /// the default branch, answering the pull request opened.</summary>
    Task<Result<PullRequestReference>> OpenAsync(FileChangeProposal proposal, CancellationToken cancellationToken = default);

    /// <summary>Writes <paramref name="content"/> to <paramref name="path"/> as another commit on
    /// the existing <paramref name="branch"/> — the branch of a pull request still pending — and
    /// answers the branch's head commit afterwards.</summary>
    Task<Result<string>> CommitAsync(
        string repository,
        string branch,
        string path,
        string content,
        string commitMessage,
        CancellationToken cancellationToken = default);
}
