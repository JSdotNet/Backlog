using Backlog.Modules.Insights.Abstractions.Services;
using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Contracts.Tasks.Services;
using Backlog.SharedKernel.Handlers;
using TasksRepositoryDirectory = Backlog.Modules.Work.Contracts.Tasks.Services.IRepositoryDirectory;

namespace Backlog.Modules.Insights.Adapters.FileSystem;

/// <summary>
/// ADAPTER — answers the Insights view's <see cref="ICompletedTaskSource"/> from
/// Work's backlog. Each <c>owner/name</c> id is resolved through the registry, by id or by
/// alias, to the aliases the scope holds; an id the registry does not know is left out, so
/// a task naming only such ids is the Brain's (local ADR 0092 §9), as on the task list.
/// </summary>
public sealed class TaskItemsCompletedTaskSource(IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>> entries, TasksRepositoryDirectory repositories)
    : ICompletedTaskSource
{
    public async Task<IReadOnlyList<CompletedTask>> GetCompletedAsync(
        DateOnly since,
        CancellationToken cancellationToken = default)
    {
        var backlog = await entries.Handle(new ListTasks.Query(), cancellationToken).ConfigureAwait(false);
        return Completed(backlog, since, repositories);
    }

    internal static IReadOnlyList<CompletedTask> Completed(
        IReadOnlyList<TaskView> backlog,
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
