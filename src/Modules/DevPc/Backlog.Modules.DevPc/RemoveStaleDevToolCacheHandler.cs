using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="RemoveStaleDevToolCache.Command"/> over the tools port.</summary>
public sealed class RemoveStaleDevToolCacheHandler(IDevToolService tools) : ICommandHandler<RemoveStaleDevToolCache.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(RemoveStaleDevToolCache.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.RemoveStaleCacheAsync(cancellationToken);
    }
}
