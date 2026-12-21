using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>ListTasks</c> use case, one file (local ADR 0085 §6).</summary>
public static class ListTasks
{
    /// <summary>Every task in the backlog, in rank order.</summary>
    public sealed record Query;

    public sealed class Handler(ITaskRepository repository)
        : IQueryHandler<Query, IReadOnlyList<TaskItemDto>>
    {
        public async Task<IReadOnlyList<TaskItemDto>> Handle(
            Query query,
            CancellationToken cancellationToken = default)
        {
            // The store returns whole aggregates already ordered.
            var tasks = await repository.ListAsync(cancellationToken);

            return [.. tasks.Select(task => task.ToDto())];
        }
    }
}
