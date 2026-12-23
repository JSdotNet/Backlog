using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="AcknowledgeDevTool.Command"/> over the tools port.</summary>
public sealed class AcknowledgeDevToolHandler(IDevToolService tools) : ICommandHandler<AcknowledgeDevTool.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(AcknowledgeDevTool.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.AcknowledgeAsync(command.Key, command.Acknowledged, cancellationToken);
    }
}
