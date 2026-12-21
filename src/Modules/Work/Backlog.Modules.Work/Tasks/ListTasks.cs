using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>ListTasks</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7). It projects every live task into <see cref="TaskView"/> through the
/// read port, in rank order, and loads no aggregate.</summary>
public sealed class ListTasksHandler(ITaskReads reads)
    : IQueryHandler<ListTasks.Query, IReadOnlyList<TaskView>>
{
    public Task<IReadOnlyList<TaskView>> Handle(
        ListTasks.Query query,
        CancellationToken cancellationToken = default) =>
        reads.ListAsync(cancellationToken);
}
