using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="UpdateDevTool.Command"/> over the tools port.</summary>
public sealed class UpdateDevToolHandler(IDevToolService tools) : ICommandHandler<UpdateDevTool.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(UpdateDevTool.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.UpdateAsync(command.Key, cancellationToken);
    }
}
