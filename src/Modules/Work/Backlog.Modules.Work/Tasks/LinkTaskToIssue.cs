using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>LinkTaskToIssue</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7).</summary>
public sealed class LinkTaskToIssueHandler(ITaskRepository entries)
    : ICommandHandler<LinkTaskToIssue.Command, Result<LinkTaskToIssue.Response>>
{
    public static readonly Error NotFound = Error.NotFound(
        "entry.not_found",
        "That entry no longer exists.");

    public Task<Result<LinkTaskToIssue.Response>> Handle(LinkTaskToIssue.Command command, CancellationToken cancellationToken = default) =>
        StaleWriteRefusal.Run(() => HandleCore(command, cancellationToken));

    private async Task<Result<LinkTaskToIssue.Response>> HandleCore(LinkTaskToIssue.Command command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var entry = await entries.GetAsync(command.Id, cancellationToken);
        if (entry is null) return NotFound;

        _ = entry.RequireLoadedAt(command.ExpectedUpdatedAt) switch
        {
            Ok => true,
            Failure => throw new StaleTaskWriteException(entry.Id),
        };

        entry.SetRepoIds(MergedRepoIds(entry, command.RepoId));
        entry.AddProjectionRef(new ProjectionRef(command.RepoId, command.ExternalId, command.TargetType));

        await entries.SaveAsync(entry, cancellationToken);
        return new LinkTaskToIssue.Response(entry.ToView());
    }

    /// <summary>
    /// The entry's existing targets in order, plus the one just pushed to unless it is
    /// already there, compared without regard to case; the existing spelling wins.
    /// </summary>
    /// <remarks>A merge, never a replacement: an entry may name several repositories
    /// (.devbook/domain/work/features.task.md#multi-repo-targeting).</remarks>
    private static IReadOnlyList<string> MergedRepoIds(TaskItem entry, string repoId) =>
        entry.RepoIds.Any(existing => string.Equals(existing, repoId, StringComparison.OrdinalIgnoreCase))
            ? [.. entry.RepoIds]
            : [.. entry.RepoIds, repoId];
}
