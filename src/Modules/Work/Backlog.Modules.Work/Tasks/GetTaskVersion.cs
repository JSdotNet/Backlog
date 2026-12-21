using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The <c>GetTaskVersion</c> use case, one file (local ADR 0085 §6).</summary>
public static class GetTaskVersion
{
    /// <summary>The version the store holds of one live task — when it was last
    /// written — or null when there is none. The token a versioned write is pinned to
    /// (<c>ITaskItems.GetUpdatedAtAsync</c>).</summary>
    public sealed record Query(Guid Id);

    public sealed class Handler(ITaskRepository repository)
        : IQueryHandler<Query, DateTimeOffset?>
    {
        public async Task<DateTimeOffset?> Handle(Query query, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(query);

            var task = await repository.GetAsync(query.Id, cancellationToken).ConfigureAwait(false);

            // The stamp the store holds, which is what a conditional save compares.
            return task?.LoadedUpdatedAt;
        }
    }
}
