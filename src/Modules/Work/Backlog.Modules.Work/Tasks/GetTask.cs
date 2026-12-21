using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>GetTask</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7). It projects one row through the read port and loads no aggregate.</summary>
public sealed class GetTaskHandler(ITaskReads reads)
    : IQueryHandler<GetTask.Query, TaskView?>
{
    public Task<TaskView?> Handle(GetTask.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        // One row, not the list: a caller that already knows which task it means
        // should not pay for reading every other one to find it.
        return reads.GetAsync(query.Id, cancellationToken);
    }
}
