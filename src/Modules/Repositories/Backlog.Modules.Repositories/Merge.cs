using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Repositories;

/// <summary>Merge the pull request now. One of the commands the one <c>PullRequests</c> runs around its cache (local ADR 0102 §10).</summary>
public static class Merge
{
    /// <summary>Merge the pull request now.</summary>
    public sealed record Command(PullRequestReference PullRequest);

    /// <summary>Merges a pull request through the source, then reads its repository again.</summary>
    internal sealed class Handler(PullRequestActs acts, IPullRequestSource source) : ICommandHandler<Command, Result>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            return acts.RunAsync(command.PullRequest, source.MergeAsync, cancellationToken);
        }
    }
}
