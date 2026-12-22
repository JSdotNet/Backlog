using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="ReadDevToolLastRun.Query"/> over the tools port.</summary>
public sealed class ReadDevToolLastRunHandler(IDevToolService tools) : IQueryHandler<ReadDevToolLastRun.Query, DevToolLastRun?>
{
    public Task<DevToolLastRun?> Handle(ReadDevToolLastRun.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return tools.ReadLastRunAsync(cancellationToken);
    }
}
