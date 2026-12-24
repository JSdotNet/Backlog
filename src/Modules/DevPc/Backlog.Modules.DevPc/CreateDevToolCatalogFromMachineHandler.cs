using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="CreateDevToolCatalogFromMachine.Command"/> over the tools port.</summary>
public sealed class CreateDevToolCatalogFromMachineHandler(IDevToolService tools) : ICommandHandler<CreateDevToolCatalogFromMachine.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(CreateDevToolCatalogFromMachine.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.CreateCatalogFromMachineAsync(cancellationToken);
    }
}
