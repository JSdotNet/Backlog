using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.DevPc.Contracts;

/// <summary>Adds a row the person filled in to the catalog (<see cref="IDevToolService.AddAsync"/>).</summary>
public static class AddDevTool
{
    /// <summary>The request the tools pane sends.</summary>
    /// <param name="Draft">The row the person filled in.</param>
    [OutsideUnitOfWork(DevPcUseCases.AFileOfItsOwn)]
    public sealed record Command(DevToolDraft Draft);
}
