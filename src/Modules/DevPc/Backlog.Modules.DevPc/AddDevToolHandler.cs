using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="AddDevTool.Command"/> over the tools port.</summary>
public sealed class AddDevToolHandler(IDevToolService tools) : ICommandHandler<AddDevTool.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(AddDevTool.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.AddAsync(command.Draft, cancellationToken);
    }
}
