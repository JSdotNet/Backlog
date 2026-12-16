using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// What a backlog entry looks like once it becomes a GitHub issue: the entry's title,
/// its markdown as the body, its tags as labels.
/// </summary>
/// <remarks>Only the issue's shape is Work's; the connection is
/// <see cref="GitHubIntegration"/>'s.</remarks>
public sealed class TasksIssues(GitHubIntegration gitHub)
{
    /// <summary>The issue an entry was already pushed to, or null.</summary>
    public static GitHubIssueLink? FindLink(TaskItemDto entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var projection = entry.Projections.LastOrDefault(
            p => string.Equals(p.TargetType, EntryProjectionDto.IssueTargetType, StringComparison.OrdinalIgnoreCase));

        if (projection is null) return null;
        if (!int.TryParse(projection.ExternalId, out var number)) return null;

        var parts = projection.RepoId.Split('/', 2);
        if (parts.Length != 2) return null;

        return new GitHubIssueLink(projection.RepoId, number);
    }

    /// <summary>Files the issue for an entry and hands back the link. Recording
    /// it on the entry is the module's job — nothing here can change one.</summary>
    public Task<GitHubIssueLink> PushAsync(
        TaskItemDto entry,
        GitHubRepositoryRef repository,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (FindLink(entry) is { } existing)
        {
            throw new GitHubException($"This entry is already {existing.RepoFullName}#{existing.IssueNumber}.");
        }

        return gitHub.CreateIssueAsync(repository, entry.Title, entry.Body, entry.Tags, cancellationToken);
    }

    // A sub-item has no push of its own: it projects as a checkbox inside the
    // entry's issue (.devbook/domain/work/domain.task.md#sub-item).
}
