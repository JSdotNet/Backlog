using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Repositories;

/// <summary>Bring the pull request's branch up to date with its base. One of the commands the one <c>PullRequests</c> runs around its cache (local ADR 0102 §10).</summary>
public static class UpdateBranch
{
    /// <summary>Bring the pull request's branch up to date with its base.</summary>
    public sealed record Command(PullRequestReference PullRequest);

    /// <summary>Updates the branch through the source, pinned to the head the kept status read, then reads the repository again.</summary>
    internal sealed class Handler(PullRequestActs acts, IPullRequestSource source) : ICommandHandler<Command, Result>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            return acts.RunAsync(command.PullRequest, source.UpdateBranchAsync, cancellationToken);
        }
    }
}
