using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.Modules.Work.Tasks.Services;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>GetTaskVersion</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7).</summary>
public sealed class GetTaskVersionHandler(ITaskRepository repository)
    : IQueryHandler<GetTaskVersion.Query, DateTimeOffset?>
{
    public async Task<DateTimeOffset?> Handle(GetTaskVersion.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var task = await repository.GetAsync(query.Id, cancellationToken).ConfigureAwait(false);

        // The stamp the store holds, which is what a conditional save compares.
        return task?.LoadedUpdatedAt;
    }
}
