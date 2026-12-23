using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="ImportDevTools.Command"/> over the tools port.</summary>
public sealed class ImportDevToolsHandler(IDevToolService tools) : ICommandHandler<ImportDevTools.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(ImportDevTools.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.ImportAsync(command.Json, cancellationToken);
    }
}
