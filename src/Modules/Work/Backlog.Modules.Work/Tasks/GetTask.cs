using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>GetTask</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7).</summary>
public sealed class GetTaskHandler(ITaskRepository repository)
    : IQueryHandler<GetTask.Query, TaskView?>
{
    public async Task<TaskView?> Handle(GetTask.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        // One row, not the list: a caller that already knows which task it means
        // should not pay for mapping every other one to find it.
        var task = await repository.GetAsync(query.Id, cancellationToken).ConfigureAwait(false);

        return task?.ToView();
    }
}
