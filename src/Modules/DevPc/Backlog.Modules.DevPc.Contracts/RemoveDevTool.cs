using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Removes one row from the catalog (<see cref="IDevToolService.RemoveAsync"/>).</summary>
public static class RemoveDevTool
{
    /// <summary>The request the tools pane sends.</summary>
    /// <param name="Key">The catalog key of the row to remove.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(string Key);
}
