using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Domain;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>LinkTaskToIssue</c> use case, one file (local ADR 0085 §6).</summary>
public static class LinkTaskToIssue
{
    /// <summary>
    /// Records on the entry that it was projected to something outside this system, such
    /// as a GitHub issue, and files it under that repository too. The host does the
    /// projecting and reports back what it created.
    /// </summary>
    /// <remarks>Term: .devbook/domain/work/domain.task.md#projection-ref</remarks>
    /// <param name="ExpectedUpdatedAt">The version the caller read the entry at, or
    /// null to link on whatever the store holds.</param>
    public sealed record Command(
        Guid Id,
        string RepoId,
        string ExternalId,
        string TargetType,
        DateTimeOffset? ExpectedUpdatedAt = null);

    public sealed class Handler(ITaskRepository entries)
        : ICommandHandler<Command, Result<TaskItemDto>>
    {
        public static readonly Error NotFound = Error.NotFound(
            "entry.not_found",
            "That entry no longer exists.");

        public async Task<Result<TaskItemDto>> Handle(
            Command command,
            CancellationToken cancellationToken = default)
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
            return entry.ToDto();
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
}
