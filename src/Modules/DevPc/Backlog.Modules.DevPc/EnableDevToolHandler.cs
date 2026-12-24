using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="EnableDevTool.Command"/> over the tools port.</summary>
public sealed class EnableDevToolHandler(IDevToolService tools) : ICommandHandler<EnableDevTool.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(EnableDevTool.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.EnableAsync(command.Key, cancellationToken);
    }
}
