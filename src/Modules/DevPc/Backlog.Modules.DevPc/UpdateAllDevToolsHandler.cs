using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="UpdateAllDevTools.Command"/> over the tools port.</summary>
public sealed class UpdateAllDevToolsHandler(IDevToolService tools) : ICommandHandler<UpdateAllDevTools.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(UpdateAllDevTools.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.UpdateAllWithProgressAsync(command.Progress, cancellationToken);
    }
}
