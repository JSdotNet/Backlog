using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Repositories;

/// <summary>Hand the pull request to GitHub's auto-merge, or withdraw that request. One of the commands the one <c>PullRequests</c> runs around its cache (local ADR 0102 §10).</summary>
public static class SetAutoMerge
{
    /// <summary>Hand the pull request to GitHub's auto-merge, or withdraw that request.</summary>
    public sealed record Command(PullRequestReference PullRequest, bool Enable);

    /// <summary>Switches auto-merge through the source, then reads the repository again.</summary>
    internal sealed class Handler(PullRequestActs acts, IPullRequestSource source) : ICommandHandler<Command, Result>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            return acts.RunAsync(
                command.PullRequest,
                (pull, token) => source.SetAutoMergeAsync(pull, command.Enable, token),
                cancellationToken);
        }
    }
}
