using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="RemoveCachedDevToolVersion.Command"/> over the tools port.</summary>
public sealed class RemoveCachedDevToolVersionHandler(IDevToolService tools) : ICommandHandler<RemoveCachedDevToolVersion.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(RemoveCachedDevToolVersion.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.RemoveCachedVersionAsync(command.Key, command.Version, cancellationToken);
    }
}
