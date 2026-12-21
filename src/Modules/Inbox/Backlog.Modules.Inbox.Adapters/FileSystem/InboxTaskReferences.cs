using System.Text.RegularExpressions;

using Backlog.Modules.Inbox.Abstractions.DataTransferObjects;
using Backlog.Modules.Inbox.Abstractions.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Inbox.Adapters.FileSystem;

/// <summary>
/// Answers the Inbox's <see cref="IInboxTaskReferences"/> port over Work's published <c>ListTasks</c> handler: each task
/// by what an item's text could name it with, and where it came from. An <c>issue</c> or <c>pull-request</c> projection
/// on an <c>owner/name</c> repository becomes its GitHub link; a session projection is left out. The source link is the
/// <c>Source:</c> line <see cref="InboxBacklogTarget.Compose"/> writes; a source id that is no guid (the sync service's
/// <c>desktop</c>) names no item. The two reads differ as the port says.
/// </summary>
internal sealed partial class InboxTaskReferences(IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> tasks) : IInboxTaskReferences
{
    public async Task<IReadOnlyList<InboxTaskReferenceDto>> OpenTasksAsync(CancellationToken cancellationToken = default)
    {
        var entries = await tasks.Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false);

        return [.. entries
            .Where(entry => entry.Status is not (EntryStatus.Done or EntryStatus.Archived))
            .Select(Reference)];
    }

    public async Task<IReadOnlyList<InboxTaskReferenceDto>> AllTasksAsync(CancellationToken cancellationToken = default)
    {
        var entries = await tasks.Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false);

        return [.. entries
            .Where(entry => entry.Status is not EntryStatus.Archived)
            .Select(Reference)];
    }

    private static InboxTaskReferenceDto Reference(TaskView entry)
    {
        var issues = Numbered(entry, EntryProjectionDto.IssueTargetType);
        var pulls = Numbered(entry, EntryProjectionDto.PullRequestTargetType);

        var sources = SourceLine().Matches(entry.Body ?? string.Empty).Select(match => match.Groups["url"].Value).ToList();

        var links = issues.Select(issue => $"https://github.com/{issue.Repo}/issues/{issue.Number}")
            .Concat(pulls.Select(pull => $"https://github.com/{pull.Repo}/pull/{pull.Number}"))
            .Concat(sources)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new InboxTaskReferenceDto(
            entry.Id,
            string.IsNullOrWhiteSpace(entry.ImportItemId) ? null : entry.ImportItemId,
            entry.Title,
            entry.RepoIds ?? [],
            issues,
            links,
            Guid.TryParse(entry.SourceInboxId, out var source) ? source : null,
            sources.FirstOrDefault(),
            entry.Status is not (EntryStatus.Done or EntryStatus.Archived),
            StatusWord(entry.Status));
    }

    /// <summary>The status as the entry grammar spells it, without its
    /// <c>!</c>.</summary>
    internal static string StatusWord(EntryStatus status) => status switch
    {
        EntryStatus.Draft => "draft",
        EntryStatus.Ready => "ready",
        EntryStatus.InProgress => "in-progress",
        EntryStatus.Done => "done",
        EntryStatus.Archived => "archived",
        _ => status.ToString().ToLowerInvariant(),
    };

    /// <summary>The entry's projections of one type on a GitHub repository,
    /// with the number they carry — a projection whose repository is not
    /// <c>owner/name</c>, or whose id is not a number, is not one a link can be
    /// made of, and is left out rather than drawn as a link to nowhere.</summary>
    private static List<InboxIssueReferenceDto> Numbered(TaskView entry, string targetType) =>
        [.. entry.Projections
            .Where(projection => string.Equals(projection.TargetType, targetType, StringComparison.OrdinalIgnoreCase)
                && projection.RepoId.Split('/').Length == 2)
            .Select(projection => int.TryParse(projection.ExternalId, out var number) && number > 0
                ? new InboxIssueReferenceDto(projection.RepoId, number)
                : null)
            .OfType<InboxIssueReferenceDto>()
            .Distinct()];

    /// <summary>The <c>Source: &lt;url&gt;</c> line a routed item's entry
    /// carries, on a line of its own.</summary>
    [GeneratedRegex(@"^Source:[ \t]*(?<url>https?://\S+)[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex SourceLine();
}
