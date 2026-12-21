using Backlog.Modules.Work.Contracts.Tasks;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Work.Tasks;

/// <summary>The handler of the <c>GetTaskVersion</c> use case, whose request and response
/// <c>Backlog.Modules.Work.Contracts</c> publishes for the screens and modules that send it
/// (local ADR 0085 §6, §7). It reads the stamp through the read port and loads no aggregate.</summary>
public sealed class GetTaskVersionHandler(ITaskReads reads)
    : IQueryHandler<GetTaskVersion.Query, DateTimeOffset?>
{
    public Task<DateTimeOffset?> Handle(GetTaskVersion.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        // The stamp the store holds, which is what a conditional save compares.
        return reads.GetVersionAsync(query.Id, cancellationToken);
    }
}
