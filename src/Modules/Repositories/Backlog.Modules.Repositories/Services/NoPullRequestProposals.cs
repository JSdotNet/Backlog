using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;

namespace Backlog.Modules.Repositories.Services;

/// <summary>The proposals of a host that composes no GitHub: every one is refused, and nothing
/// is written anywhere.</summary>
internal sealed class NoPullRequestProposals : IPullRequestProposals
{
    private static Error Refusal { get; } =
        PullRequestErrors.Refused("No GitHub is composed on this device, so Backlog cannot propose a change as a pull request.");

    public Task<Result<PullRequestReference>> OpenAsync(FileChangeProposal proposal, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<PullRequestReference>>(Result.Failure<PullRequestReference>(Refusal));

    public Task<Result<string>> CommitAsync(
        string repository,
        string branch,
        string path,
        string content,
        string commitMessage,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<string>>(Result.Failure<string>(Refusal));
}
