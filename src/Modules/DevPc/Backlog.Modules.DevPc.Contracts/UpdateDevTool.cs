using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Updates one tool to its catalog version, as a row's Update starts it (<see cref="IDevToolService.UpdateAsync"/>).</summary>
public static class UpdateDevTool
{
    /// <summary>The request the tools pane sends.</summary>
    /// <param name="Key">The catalog key of the row to update.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(string Key);
}
