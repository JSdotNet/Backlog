using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="RemoveDevTool.Command"/> over the tools port.</summary>
public sealed class RemoveDevToolHandler(IDevToolService tools) : ICommandHandler<RemoveDevTool.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(RemoveDevTool.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.RemoveAsync(command.Key, cancellationToken);
    }
}
