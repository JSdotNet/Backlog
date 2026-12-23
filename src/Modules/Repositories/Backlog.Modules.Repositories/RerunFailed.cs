using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Repositories;

/// <summary>Run the failed GitHub Actions runs behind the head commit's failed checks again. One of the commands the one <c>PullRequests</c> runs around its cache (local ADR 0102 §10).</summary>
public static class RerunFailed
{
    /// <summary>Run the failed GitHub Actions runs behind the head commit's failed checks again.</summary>
    public sealed record Command(PullRequestReference PullRequest);

    /// <summary>Asks the source to re-run every failed Actions run — each once, all of them, a partial refusal said with how many went through — then reads the repository again.</summary>
    internal sealed class Handler(PullRequestActs acts, IPullRequestSource source) : ICommandHandler<Command, Result>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            return acts.RunAsync(command.PullRequest, source.RerunFailedAsync, cancellationToken);
        }
    }
}
