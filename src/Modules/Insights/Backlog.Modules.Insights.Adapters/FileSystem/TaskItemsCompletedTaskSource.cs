using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using TasksRepositoryDirectory = Backlog.Modules.Work.Abstractions.Tasks.Services.IRepositoryDirectory;

namespace Backlog.Modules.Insights.Adapters.FileSystem;

/// <summary>
/// ADAPTER — answers the dashboard's <see cref="ICompletedTaskSource"/> from the Tasks
/// context's backlog.
/// <para>
/// A task's repositories are stored as <c>owner/name</c> ids and the dashboard's scope
/// holds aliases, so each id is resolved through the registry here — by id or by alias,
/// so a legacy alias-shaped value still matches its chip. An id the registry does not
/// know is left out: it matches no chip, and a task naming only such ids is filed
/// against no configured repository, which makes it the Brain's (local ADR 0027) — the
/// same answer the task list gives the row, which shows no repository either.
/// </para>
/// </summary>
public sealed class TaskItemsCompletedTaskSource(ITaskItems entries, TasksRepositoryDirectory repositories)
    : ICompletedTaskSource
{
    public async Task<IReadOnlyList<CompletedTask>> GetCompletedAsync(
        DateOnly since,
        CancellationToken cancellationToken = default)
    {
        var backlog = await entries.ListAsync(cancellationToken).ConfigureAwait(false);
        return Completed(backlog, since, repositories);
    }

    internal static IReadOnlyList<CompletedTask> Completed(
        IReadOnlyList<TaskItemDto> backlog,
        DateOnly since,
        TasksRepositoryDirectory repositories) =>
    [
        .. backlog
            .Where(entry => entry.CompletedOn is { } day && day >= since)
            .Select(entry => new CompletedTask(
                entry.CompletedOn!.Value,
                entry.Effort,
                [
                    .. (entry.RepoIds ?? [])
                        .Select(id => repositories.Resolve(id)?.Alias)
                        .OfType<string>()
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                ]))
    ];
}
