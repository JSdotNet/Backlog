using Backlog.Modules.Repositories.Contracts.DataTransferObjects;
using Backlog.Modules.Repositories.Contracts.Services;
using Backlog.Modules.Repositories.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Repositories;

/// <summary>Take a draft out of draft. One of the commands the one <c>PullRequests</c> runs around its cache (local ADR 0102 §10).</summary>
public static class MarkReady
{
    /// <summary>Take a draft out of draft.</summary>
    public sealed record Command(PullRequestReference PullRequest);

    /// <summary>Marks the draft ready for review through the source, then reads the repository again.</summary>
    internal sealed class Handler(PullRequestActs acts, IPullRequestSource source) : ICommandHandler<Command, Result>
    {
        public Task<Result> Handle(Command command, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            return acts.RunAsync(command.PullRequest, source.MarkReadyForReviewAsync, cancellationToken);
        }
    }
}
