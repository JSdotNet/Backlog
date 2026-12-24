using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>CountTasks</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7). The store counts; nothing is loaded.</summary>
public sealed class CountTasksHandler(ITaskReads reads)
    : IQueryHandler<CountTasks.Query, int>
{
    public Task<int> Handle(CountTasks.Query query, CancellationToken cancellationToken = default) =>
        reads.CountAsync(cancellationToken);
}
