using Backlog.Modules.DevPc.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc;

/// <summary>Handles <see cref="CreateDevToolCatalog.Command"/> over the tools port.</summary>
public sealed class CreateDevToolCatalogHandler(IDevToolService tools) : ICommandHandler<CreateDevToolCatalog.Command, DevToolActionResult>
{
    public Task<DevToolActionResult> Handle(CreateDevToolCatalog.Command command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return tools.CreateCatalogAsync(cancellationToken);
    }
}
