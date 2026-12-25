using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Creates the tool catalog from what this machine has installed (<see cref="IDevToolService.CreateCatalogFromMachineAsync"/>).</summary>
public static class CreateDevToolCatalogFromMachine
{
    /// <summary>The request the tools pane and Dev PCs' start screen send; it carries nothing.</summary>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command;
}
