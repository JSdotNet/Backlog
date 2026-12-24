using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="DisableDevTool.Command"/> over the tools port.</summary>
public sealed class DisableDevToolHandler(IDevToolService tools) : ICommandHandler<DisableDevTool.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(DisableDevTool.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.DisableAsync(command.Key, cancellationToken);
    }
}
