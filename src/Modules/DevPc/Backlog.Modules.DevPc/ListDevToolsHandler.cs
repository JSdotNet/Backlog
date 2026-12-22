using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="ListDevTools.Query"/> over the tools port.</summary>
public sealed class ListDevToolsHandler(IDevToolService tools) : IQueryHandler<ListDevTools.Query, DevToolCatalog>
{
    public Task<DevToolCatalog> Handle(ListDevTools.Query query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return tools.ListAsync(cancellationToken);
    }
}
