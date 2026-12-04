using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.DataTransferObjects;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Repositories.Services;

/// <summary>The branch checks of a host that composes no GitHub: nothing is known, so no target
/// ever turns red.</summary>
internal sealed class NoBranchChecks : IBranchChecks
{
    public Task<BranchChecks> ReadAsync(string repository, string branch, CancellationToken cancellationToken = default) =>
        Task.FromResult(BranchChecks.Unknown);
}

/// <summary>The reverts of a host that composes no GitHub: every one is refused.</summary>
internal sealed class NoPullRequestReverts : IPullRequestReverts
{
    public Task<Result<PullRequestReference>> OpenRevertAsync(PullRequestReference pullRequest, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<PullRequestReference>>(Result.Failure<PullRequestReference>(
            PullRequestErrors.Refused("No GitHub is composed on this device, so Backlog cannot open a revert.")));
}
