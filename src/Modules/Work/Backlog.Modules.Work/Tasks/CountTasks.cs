using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>CountTasks</c> use case, one file (local ADR 0085 §6).</summary>
public static class CountTasks
{
    /// <summary>How many live tasks the backlog holds.</summary>
    public sealed record Query;

    public sealed class Handler(ITaskRepository repository)
        : IQueryHandler<Query, int>
    {
        public Task<int> Handle(Query query, CancellationToken cancellationToken = default) =>
            repository.CountAsync(cancellationToken);
    }
}
