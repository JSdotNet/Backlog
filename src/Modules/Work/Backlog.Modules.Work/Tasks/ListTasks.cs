using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>ListTasks</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7).</summary>
public sealed class ListTasksHandler(ITaskRepository repository)
    : IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>
{
    public async Task<IReadOnlyList<TaskView>> Handle(
        ListTasks.Query query,
        CancellationToken cancellationToken = default)
    {
        // The store returns whole aggregates already ordered.
        var tasks = await repository.ListAsync(cancellationToken);

        return [.. tasks.Select(task => task.ToView())];
    }
}
