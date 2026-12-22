using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Creates an empty tool catalog where none is (<see cref="IDevToolService.CreateCatalogAsync"/>).</summary>
public static class CreateDevToolCatalog
{
    /// <summary>The request the tools pane sends; it carries nothing.</summary>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command;
}
