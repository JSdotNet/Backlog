using Backlog.Modules.Work.Contracts.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>GetTask</c> use case, one file (local ADR 0085 §6).</summary>
public static class GetTask
{
    /// <summary>One live task by its id, or null when there is none.</summary>
    public sealed record Query(Guid Id);

    public sealed class Handler(ITaskRepository repository)
        : IQueryHandler<Query, TaskItemDto?>
    {
        public async Task<TaskItemDto?> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            // One row, not the list: a caller that already knows which task it means
            // should not pay for mapping every other one to find it.
            var task = await repository.GetAsync(query.Id, cancellationToken).ConfigureAwait(false);

            return task?.ToDto();
        }
    }
}
